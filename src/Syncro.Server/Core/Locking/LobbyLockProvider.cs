using System.Collections.Concurrent;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.Locking;

internal sealed class LobbyLockProvider : ILobbyLockProvider, IStaleEntryCleanable, IDisposable
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();
    private readonly ConcurrentDictionary<Guid, long> _lastAccessTicks = new();
    private readonly TimeProvider _timeProvider;

    public LobbyLockProvider() : this(TimeProvider.System) { }

    public LobbyLockProvider(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public SemaphoreSlim GetLock(Guid lobbyId)
    {
        _lastAccessTicks[lobbyId] = _timeProvider.GetUtcNow().Ticks;
        return _locks.GetOrAdd(lobbyId, _ => new SemaphoreSlim(1, 1));
    }

    public void Release(Guid lobbyId)
    {
        // Only evict the lock entry if it is currently completely unheld (CurrentCount == 1).
        // If another caller is currently holding or waiting on it, leave it in the dictionary
        // so subsequent callers share the exact same SemaphoreSlim instance (preserving mutual exclusion).
        // Never call Dispose() on evicted semaphores to avoid ObjectDisposedException races with GetLock().
        if (_locks.TryGetValue(lobbyId, out var sem) &&
            sem.CurrentCount > 0 &&
            _locks.TryRemove(KeyValuePair.Create(lobbyId, sem)))
        {
            _lastAccessTicks.TryRemove(lobbyId, out _);
        }
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var cutoff = _timeProvider.GetUtcNow().Ticks - maxAge.Ticks;
        var removed = 0;
        foreach (var (lobbyId, lastTick) in _lastAccessTicks)
        {
            if (lastTick >= cutoff)
                continue;

            if (_locks.TryGetValue(lobbyId, out var sem) &&
                sem.CurrentCount > 0 &&
                _locks.TryRemove(KeyValuePair.Create(lobbyId, sem)))
            {
                _lastAccessTicks.TryRemove(lobbyId, out _);
                // Intentionally do NOT call sem.Dispose() — see Release() comment above.
                removed++;
            }
        }
        return removed;
    }

    public void Dispose()
    {
        foreach (var sem in _locks.Values.ToList())
            sem.Dispose();
        _locks.Clear();
    }
}
