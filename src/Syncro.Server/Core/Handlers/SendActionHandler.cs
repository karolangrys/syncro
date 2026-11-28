using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.Handlers;

internal sealed class SendActionHandler : ISendActionHandler
{
    private readonly IGameStateStore _gameStateStore;
    private readonly IGameActionCore _actionCore;
    private readonly IDistributedGameExecutor _executor;
    private readonly IPostActionPublisher _postActionPublisher;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<SendActionHandler> _logger;

    public SendActionHandler(
        IGameStateStore gameStateStore,
        IGameActionCore actionCore,
        IDistributedGameExecutor executor,
        IPostActionPublisher postActionPublisher,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<SendActionHandler> logger)
    {
        _gameStateStore = gameStateStore;
        _actionCore = actionCore;
        _executor = executor;
        _postActionPublisher = postActionPublisher;
        _optionsMonitor = options;
        _logger = logger;
    }

    private readonly record struct SendActionState(SendActionRequest Request, string CallerId);

    public async Task<ActionAck> HandleAsync(SendActionRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        var state = new SendActionState(request, callerId);
        var result = await _executor.ExecuteAsync(
            request.LobbyId,
            state,
            operation: async (s, innerCt) =>
            {
                var stateModel = await _gameStateStore.LoadAsync(s.Request.GameId, innerCt).ConfigureAwait(false);
                if (stateModel == null)
                    return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.NotFound, Revision: -1));

                if (stateModel.LobbyId != s.Request.LobbyId)
                    return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.NotFound, Revision: -1));

                if (stateModel.Status != SyncroGameStatus.Running && stateModel.Status != SyncroGameStatus.Paused)
                    return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.InvalidRequest, stateModel.Revision, ErrorCode: "GAME_NOT_ACTIVE"));

                if (s.Request.ExpectedRevision.HasValue && stateModel.Revision != s.Request.ExpectedRevision.Value)
                {
                    _logger.LogWarning("SendAction revision conflict for game {GameId}: expected {Expected}, got {Actual}",
                        s.Request.GameId, s.Request.ExpectedRevision.Value, stateModel.Revision);
                    return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.Conflict, stateModel.Revision));
                }

                return await _actionCore.ApplyCoreAsync(stateModel, s.Request.ActionType, s.Request.Payload, s.CallerId, s.Request.LobbyId, innerCt).ConfigureAwait(false);
            },
            onNotOwner: (_, _) => Task.FromResult(new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.NotOwner, Revision: -1, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs))),
            onLockTimeout: (_, _) => Task.FromResult(new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.ServiceUnavailable, Revision: -1, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs))),
            ct: ct).ConfigureAwait(false);

        await _postActionPublisher.PublishResultAsync(request.LobbyId, result, ct).ConfigureAwait(false);

        if (result.Ack.Accepted)
            _logger.LogDebug("Action {ActionType} accepted for game {GameId}, new revision {Revision}",
                request.ActionType, request.GameId, result.Ack.Revision);

        return result.Ack;
    }
}
