using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.Handlers.Pipeline;

internal sealed class CompletionDetectStep : IPostApplyStep
{
    private readonly IGameCompletionOrchestrator _completionOrchestrator;
    private readonly ILogger<CompletionDetectStep> _logger;

    public CompletionDetectStep(IGameCompletionOrchestrator completionOrchestrator, ILogger<CompletionDetectStep> logger)
    {
        _completionOrchestrator = completionOrchestrator;
        _logger = logger;
    }

    public int Order => 50;

    public async Task ExecuteAsync(PostApplyContext context, CancellationToken ct)
    {
        if (context.NewState.Status == SyncroGameStatus.Finished)
        {
            _logger.LogInformation("Game {GameId} finished naturally in lobby {LobbyId}", context.NewState.GameId, context.LobbyId);
            await _completionOrchestrator.CompleteAsync(
                context.LobbyId,
                context.NewState.GameId,
                SyncroGameStatus.Finished,
                null,
                ct,
                broadcastLobbyUpdates: false).ConfigureAwait(false);
        }
        else if (context.NewState.Status == SyncroGameStatus.Aborted)
        {
            var abortedBy = string.IsNullOrWhiteSpace(context.ActorPlayerId)
                ? SyncroConstants.SystemPlayerId
                : context.ActorPlayerId;
            _logger.LogInformation("Game {GameId} aborted by runtime in lobby {LobbyId}", context.NewState.GameId, context.LobbyId);
            await _completionOrchestrator.CompleteAsync(
                context.LobbyId,
                context.NewState.GameId,
                SyncroGameStatus.Aborted,
                abortedBy,
                ct,
                broadcastLobbyUpdates: false).ConfigureAwait(false);
        }
    }
}
