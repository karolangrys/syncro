using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

internal sealed class InMemoryActionRateLimiter : IActionRateLimiter, IStaleEntryCleanable
{
    private readonly ConcurrentDictionary<string, Queue<long>> _timestamps = new();
    private readonly ConcurrentDictionary<string, long> _lastEnqueueTicks = new();
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly TimeProvider _timeProvider;

    public InMemoryActionRateLimiter(IOptionsMonitor<SyncroOptions> options, TimeProvider? timeProvider = null)
    {
        _optionsMonitor = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public bool IsAllowed(string playerId, out int retryAfterMs)
    {
        retryAfterMs = 0;
        var opts = _optionsMonitor.CurrentValue;
        if (opts.ActionRateLimitPerSecond <= 0)
            return true;

        var now = _timeProvider.GetUtcNow().Ticks;
        var windowTicks = TimeSpan.FromSeconds(1).Ticks;
        var queue = _timestamps.GetOrAdd(playerId, _ => new Queue<long>());

        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() > windowTicks)
                queue.Dequeue();

            if (queue.Count >= opts.ActionRateLimitPerSecond)
            {
                var oldestTick = queue.Peek();
                retryAfterMs = (int)TimeSpan.FromTicks(windowTicks - (now - oldestTick)).TotalMilliseconds + 1;
                return false;
            }

            queue.Enqueue(now);
            _lastEnqueueTicks[playerId] = now;
            return true;
        }
    }

    public void Clear(string playerId)
    {
        _timestamps.TryRemove(playerId, out _);
        _lastEnqueueTicks.TryRemove(playerId, out _);
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var cutoff = _timeProvider.GetUtcNow().Ticks - maxAge.Ticks;
        var removed = 0;
        foreach (var (playerId, queue) in _timestamps)
        {
            _lastEnqueueTicks.TryGetValue(playerId, out var lastTick);
            if (queue.Count != 0 && lastTick >= cutoff)
                continue;

            lock (queue)
            {
                if (_timestamps.TryRemove(playerId, out _))
                {
                    _lastEnqueueTicks.TryRemove(playerId, out _);
                    removed++;
                }
            }
        }
        return removed;
    }
}
