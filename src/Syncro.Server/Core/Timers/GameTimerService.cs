using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Syncro.Server.Core.Timers;

internal sealed class GameTimerService : IGameTimerService, IDisposable
{
    private sealed class TimerEntry
    {
        public Guid GameId { get; }
        public string TimerName { get; }
        public CancellationTokenSource Cts { get; }
        public DateTimeOffset ExpirationTime { get; }

        public TimerEntry(Guid gameId, string timerName, CancellationTokenSource cts, DateTimeOffset expirationTime)
        {
            GameId = gameId;
            TimerName = timerName;
            Cts = cts;
            ExpirationTime = expirationTime;
        }
    }

    private readonly ConcurrentDictionary<string, TimerEntry> _timers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, Guid> _gameLobbies = new();
    private readonly ILogger<GameTimerService> _logger;
    private readonly TimeProvider _timeProvider;

    public GameTimerService(ILogger<GameTimerService> logger, TimeProvider? timeProvider = null)
    {
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    private static string Key(Guid gameId, string timerName) => $"{gameId}:{timerName}";

    public void TrackLobby(Guid gameId, Guid lobbyId)
    {
        if (lobbyId != Guid.Empty)
            _gameLobbies[gameId] = lobbyId;
    }

    public IReadOnlyCollection<Guid> GetActiveLobbyIds()
    {
        var lobbies = new HashSet<Guid>();
        foreach (var (_, entry) in _timers)
        {
            if (_gameLobbies.TryGetValue(entry.GameId, out var lobbyId))
                lobbies.Add(lobbyId);
        }
        return lobbies;
    }

    public void Schedule(Guid gameId, string timerName, TimeSpan delay, Func<CancellationToken, Task> onExpired)
    {
        var key = Key(gameId, timerName);
        var clampedDelay = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        var cts = new CancellationTokenSource();
        var entry = new TimerEntry(gameId, timerName, cts, _timeProvider.GetUtcNow() + clampedDelay);

        while (true)
        {
            if (_timers.TryGetValue(key, out var old))
            {
                if (_timers.TryUpdate(key, entry, old))
                {
                    old.Cts.Cancel();
                    break;
                }
            }
            else if (_timers.TryAdd(key, entry))
            {
                break;
            }
        }

        _ = RunAsync(key, clampedDelay, onExpired, entry)
            .ContinueWith(
                t => _logger.LogError(t.Exception, "Unobserved timer error for key {Key}", key),
                TaskContinuationOptions.OnlyOnFaulted);
    }

    public bool TryUpdate(Guid gameId, string timerName, TimeSpan delay)
    {
        var key = Key(gameId, timerName);
        if (_timers.TryGetValue(key, out var entry))
        {
            var newExpiration = _timeProvider.GetUtcNow() + delay;
            if (Math.Abs((entry.ExpirationTime - newExpiration).TotalMilliseconds) < 50)
                return true;
        }
        return false;
    }

    public void Cancel(Guid gameId, string timerName)
    {
        var key = Key(gameId, timerName);
        if (_timers.TryRemove(key, out var existing))
        {
            // Only signal cancellation; RunAsync unconditionally disposes entry.Cts in its outer finally block.
            existing.Cts.Cancel();
        }
    }

    public void CancelExcept(Guid gameId, IReadOnlySet<string> activeTimerNames)
    {
        var prefix = $"{gameId}:";
        foreach (var kvp in _timers)
        {
            if (kvp.Key.StartsWith(prefix, StringComparison.Ordinal) &&
                !activeTimerNames.Contains(kvp.Value.TimerName) &&
                _timers.TryRemove(kvp))
            {
                kvp.Value.Cts.Cancel();
            }
        }
    }

    public void CancelAll(Guid gameId)
    {
        var prefix = $"{gameId}:";
        foreach (var kvp in _timers)
        {
            if (kvp.Key.StartsWith(prefix, StringComparison.Ordinal) && _timers.TryRemove(kvp))
            {
                kvp.Value.Cts.Cancel();
            }
        }
        _gameLobbies.TryRemove(gameId, out _);
    }

    private async Task RunAsync(string key, TimeSpan delay, Func<CancellationToken, Task> onExpired, TimerEntry entry)
    {
        try
        {
            await Task.Delay(delay, _timeProvider, entry.Cts.Token).ConfigureAwait(false);
            if (entry.Cts.IsCancellationRequested)
                return;

            if (!_timers.TryRemove(KeyValuePair.Create(key, entry)))
                return;

            if (!entry.Cts.IsCancellationRequested)
                await onExpired(entry.Cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal cancellation — timer was reset, cancelled, or disposed.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in game timer callback for key {Key}", key);
        }
        finally
        {
            entry.Cts.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var kvp in _timers)
        {
            if (_timers.TryRemove(kvp))
                kvp.Value.Cts.Cancel();
        }
        _gameLobbies.Clear();
    }
}
