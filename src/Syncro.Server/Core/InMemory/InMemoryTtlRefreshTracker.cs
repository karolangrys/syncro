using System.Collections.Concurrent;
using Syncro.Server.Core.Cleanup;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.InMemory;

internal sealed class InMemoryTtlRefreshTracker : ITtlRefreshTracker, IStaleEntryCleanable
{
    private readonly ConcurrentDictionary<Guid, long> _lastRefreshTicks = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryTtlRefreshTracker() : this(TimeProvider.System) { }

    public InMemoryTtlRefreshTracker(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public bool ShouldRefreshAndMark(Guid lobbyId, TimeSpan interval)
    {
        var now = _timeProvider.GetUtcNow().Ticks;
        var intervalTicks = interval.Ticks;

        while (true)
        {
            var last = _lastRefreshTicks.GetOrAdd(lobbyId, now);
            if (last == now) return true;
            if (now - last < intervalTicks) return false;
            if (_lastRefreshTicks.TryUpdate(lobbyId, now, last)) return true;
        }
    }

    public void Clear(Guid lobbyId) => _lastRefreshTicks.TryRemove(lobbyId, out _);

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var cutoff = _timeProvider.GetUtcNow().Ticks - maxAge.Ticks;
        var removed = 0;
        foreach (var (lobbyId, lastTick) in _lastRefreshTicks)
        {
            if (lastTick < cutoff && _lastRefreshTicks.TryRemove(lobbyId, out _))
                removed++;
        }
        return removed;
    }
}
