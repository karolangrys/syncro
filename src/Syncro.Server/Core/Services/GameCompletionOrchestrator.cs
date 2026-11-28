using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Services;

internal sealed class GameCompletionOrchestrator : IGameCompletionOrchestrator
{
    private readonly IGameTimerService _timerService;
    private readonly IGameFinalizationService _finalizationService;
    private readonly IEnumerable<IGameLifecycleHandler> _lifecycleHandlers;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly ILogger<GameCompletionOrchestrator> _logger;

    public GameCompletionOrchestrator(
        IGameTimerService timerService,
        IGameFinalizationService finalizationService,
        IEnumerable<IGameLifecycleHandler> lifecycleHandlers,
        ILobbyBroadcaster lobbyBroadcaster,
        ILogger<GameCompletionOrchestrator> logger)
    {
        _timerService = timerService;
        _finalizationService = finalizationService;
        _lifecycleHandlers = lifecycleHandlers;
        _lobbyBroadcaster = lobbyBroadcaster;
        _logger = logger;
    }

    public async Task CompleteAsync(
        Guid lobbyId,
        Guid gameId,
        SyncroGameStatus finalStatus,
        string? abortedByPlayerId,
        CancellationToken ct,
        bool broadcastLobbyUpdates = true)
    {
        if (finalStatus == SyncroGameStatus.Aborted)
            ArgumentNullException.ThrowIfNull(abortedByPlayerId);

        _timerService.CancelAll(gameId);
        _logger.LogDebug("Game {GameId} completion triggered in lobby {LobbyId} (status={FinalStatus})", gameId, lobbyId, finalStatus);
        await _finalizationService.FinalizeAsync(lobbyId, gameId, finalStatus, ct, broadcastLobbyUpdates).ConfigureAwait(false);

        foreach (var handler in _lifecycleHandlers)
        {
            try
            {
                if (finalStatus == SyncroGameStatus.Aborted)
                    await handler.OnGameAbortedAsync(lobbyId, gameId, abortedByPlayerId!, ct).ConfigureAwait(false);
                else
                    await handler.OnGameFinishedAsync(lobbyId, gameId, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in lifecycle handler {HandlerType} for game {GameId}", handler.GetType().Name, gameId);
            }
        }

        if (broadcastLobbyUpdates && finalStatus == SyncroGameStatus.Aborted && abortedByPlayerId is not null)
        {
            await _lobbyBroadcaster.BroadcastGameAbortedAsync(
                lobbyId,
                new GameAborted(lobbyId, gameId, abortedByPlayerId),
                ct).ConfigureAwait(false);
        }
    }
}
