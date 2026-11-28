using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.Timers;

internal sealed class GameTimerExecutor : IGameTimerExecutor
{
    private static readonly TimeSpan LockContentionRetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IGameTimerService _timerService;
    private readonly ILogger<GameTimerExecutor> _logger;

    public GameTimerExecutor(
        IServiceScopeFactory scopeFactory,
        IGameTimerService timerService,
        ILogger<GameTimerExecutor> logger)
    {
        _scopeFactory = scopeFactory;
        _timerService = timerService;
        _logger = logger;
    }

    public void ScheduleIfNeeded(IGameLifecycle runtime, GameState state, Guid lobbyId)
    {
        if (runtime is not ITimedGame timedRuntime)
            return;

        if (state.Status != SyncroGameStatus.Running)
        {
            _timerService.CancelAll(state.GameId);
            return;
        }

        _timerService.TrackLobby(state.GameId, lobbyId);

        var timers = timedRuntime.GetGameTimers(state);
        var activeNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (timerName, delay) in timers)
        {
            if (delay is null)
            {
                _timerService.Cancel(state.GameId, timerName);
                continue;
            }

            activeNames.Add(timerName);

            if (_timerService.TryUpdate(state.GameId, timerName, delay.Value))
                continue;

            _timerService.Schedule(state.GameId, timerName, delay.Value,
                ct => HandleTimerExpiredAsync(state.GameId, lobbyId, timerName, ct));
        }

        // Automatically cancel any previously scheduled timer omitted from GetGameTimers(state)
        _timerService.CancelExcept(state.GameId, activeNames);
    }

    public void CancelAll(Guid gameId) => _timerService.CancelAll(gameId);

    private async Task HandleTimerExpiredAsync(Guid gameId, Guid lobbyId, string timerName, CancellationToken ct)
    {
        _logger.LogInformation("Timer '{TimerName}' expired for game {GameId} in lobby {LobbyId}", timerName, gameId, lobbyId);

        using var scope = _scopeFactory.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IDistributedGameExecutor>();
        var gameStateStore = scope.ServiceProvider.GetRequiredService<IGameStateStore>();
        var actionCore = scope.ServiceProvider.GetRequiredService<IGameActionCore>();
        var postActionPublisher = scope.ServiceProvider.GetRequiredService<IPostActionPublisher>();

        var shouldRetryOnContention = false;

        var result = await executor.ExecuteAsync<ApplyCoreResult?>(
            lobbyId,
            operation: async innerCt =>
            {
                var current = await gameStateStore.LoadAsync(gameId, innerCt).ConfigureAwait(false);
                if (current is null) return null;
                if (current.Status != SyncroGameStatus.Running) return null;

                var res = await actionCore.ApplyTimerCoreAsync(current, timerName, lobbyId, innerCt).ConfigureAwait(false);
                if (!res.Ack.Accepted)
                {
                    _logger.LogWarning("Timer '{TimerName}' rejected for game {GameId}: {ReasonCode}", timerName, gameId, res.Ack.ReasonCode);
                    return null;
                }

                return res;
            },
            onNotOwner: _ =>
            {
                _logger.LogDebug("Timer '{TimerName}' skipped for game {GameId} — lobby {LobbyId} owned by another instance",
                    timerName, gameId, lobbyId);
                return Task.FromResult<ApplyCoreResult?>(null);
            },
            onLockTimeout: _ =>
            {
                _logger.LogWarning("Timer '{TimerName}' delayed for game {GameId} — lobby lock busy, scheduling retry", timerName, gameId);
                shouldRetryOnContention = true;
                return Task.FromResult<ApplyCoreResult?>(null);
            },
            ct).ConfigureAwait(false);

        if (shouldRetryOnContention && !ct.IsCancellationRequested)
        {
            _timerService.Schedule(gameId, timerName, LockContentionRetryDelay,
                retryCt => HandleTimerExpiredAsync(gameId, lobbyId, timerName, retryCt));
            return;
        }

        if (result.HasValue)
            await postActionPublisher.PublishResultAsync(lobbyId, result.Value, ct).ConfigureAwait(false);
    }
}
