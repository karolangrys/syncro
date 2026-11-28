using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.Handlers.Pipeline;

namespace Syncro.Server.Core.Handlers;

internal sealed class GameActionApplier : IGameActionCore
{
    private readonly IGameRuntimeRegistry _runtimeRegistry;
    private readonly IGameStateStore _gameStateStore;
    private readonly IPostApplyStep[] _postApplySteps;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<GameActionApplier> _logger;

    public GameActionApplier(
        IGameRuntimeRegistry runtimeRegistry,
        IGameStateStore gameStateStore,
        IEnumerable<IPostApplyStep> postApplySteps,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<GameActionApplier> logger)
    {
        _runtimeRegistry = runtimeRegistry;
        _gameStateStore = gameStateStore;
        _postApplySteps = postApplySteps.OrderBy(s => s.Order).ToArray();
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<ApplyCoreResult> ApplyCoreAsync(
        GameState currentState,
        string actionType,
        string? payload,
        string playerId,
        Guid lobbyId,
        CancellationToken ct)
    {
        if (string.Equals(playerId, SyncroConstants.SystemPlayerId, StringComparison.Ordinal))
        {
            _logger.LogWarning("Rejected reserved system playerId in ApplyCoreAsync for game {GameId}", currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.Unauthorized, currentState.Revision));
        }

        if (!_runtimeRegistry.TryGetRuntime(currentState.GameType, out var runtime))
        {
            _logger.LogError("Unknown game type '{GameType}' stored in state {GameId}", currentState.GameType, currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        ActionResult result;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_optionsMonitor.CurrentValue.GameRuntimeTimeout);
        try
        {
            result = await runtime.ApplyActionAsync(currentState, actionType, payload, playerId, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Game runtime timed out in ApplyActionAsync for game {GameId}", currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Game runtime error in ApplyActionAsync for game {GameId}", currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        return await CommitActionResultAsync(currentState, runtime, result, playerId, lobbyId, ct).ConfigureAwait(false);
    }

    public async Task<ApplyCoreResult> ApplyTimerCoreAsync(
        GameState currentState,
        string timerName,
        Guid lobbyId,
        CancellationToken ct)
    {
        if (!_runtimeRegistry.TryGetRuntime(currentState.GameType, out var runtime))
        {
            _logger.LogError("Unknown game type '{GameType}' stored in state {GameId}", currentState.GameType, currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        if (runtime is not ITimedGame timedRuntime)
        {
            _logger.LogWarning("Timer '{TimerName}' fired for non-timed game runtime '{GameType}'", timerName, currentState.GameType);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.InvalidRequest, currentState.Revision));
        }

        ActionResult result;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_optionsMonitor.CurrentValue.GameRuntimeTimeout);
        try
        {
            result = await timedRuntime.OnTimerExpiredAsync(currentState, timerName, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Game runtime timed out in OnTimerExpiredAsync ('{TimerName}') for game {GameId}", timerName, currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Game runtime error in OnTimerExpiredAsync ('{TimerName}') for game {GameId}", timerName, currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        return await CommitActionResultAsync(currentState, runtime, result, SyncroConstants.SystemPlayerId, lobbyId, ct).ConfigureAwait(false);
    }

    private async Task<ApplyCoreResult> CommitActionResultAsync(
        GameState currentState,
        IGameLifecycle runtime,
        ActionResult result,
        string actorPlayerId,
        Guid lobbyId,
        CancellationToken ct)
    {
        if (result is ActionResult.Rejected rejected)
        {
            return new ApplyCoreResult(new ActionAck(
                false,
                rejected.Reason,
                currentState.Revision,
                ErrorCode: rejected.ErrorCode,
                Message: rejected.Message));
        }

        var accepted = (ActionResult.Accepted)result;
        var newState = accepted.NewState;

        if (newState.GameId != currentState.GameId ||
            newState.LobbyId != currentState.LobbyId ||
            !string.Equals(newState.GameType, currentState.GameType, StringComparison.Ordinal))
        {
            _logger.LogError(
                "Game runtime '{GameType}' mutated immutable GameState envelope fields for game {GameId}.",
                currentState.GameType,
                currentState.GameId);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        if (newState.Revision <= currentState.Revision)
        {
            _logger.LogError(
                "Game runtime '{GameType}' returned Revision {NewRevision} which is not greater than current {CurrentRevision}.",
                currentState.GameType,
                newState.Revision,
                currentState.Revision);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.GameError, currentState.Revision));
        }

        var saved = await _gameStateStore.SaveAsync(newState, _optionsMonitor.CurrentValue.GameStateTtl, ct).ConfigureAwait(false);
        if (!saved)
        {
            _logger.LogWarning("CAS conflict saving state for game {GameId} at revision {Revision}", currentState.GameId, newState.Revision);
            return new ApplyCoreResult(new ActionAck(false, SyncroReasonCode.Conflict, currentState.Revision));
        }

        var context = new PostApplyContext(currentState, newState, runtime, accepted.Events, lobbyId, actorPlayerId);
        foreach (var step in _postApplySteps)
        {
            await step.ExecuteAsync(context, ct).ConfigureAwait(false);
        }

        var isFinished = newState.Status == SyncroGameStatus.Finished;
        var isAborted = newState.Status == SyncroGameStatus.Aborted;
        return new ApplyCoreResult(
            new ActionAck(true, SyncroReasonCode.Ok, newState.Revision),
            newState,
            runtime,
            isFinished,
            accepted.Events,
            accepted.AffectedPlayers,
            isAborted,
            isAborted ? actorPlayerId : null);
    }
}
