using System.Collections.Concurrent;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryShardHealthRegistry : IShardHealthRegistry, IStaleEntryCleanable
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _heartbeats = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;

    public InMemoryShardHealthRegistry() : this(TimeProvider.System) { }

    public InMemoryShardHealthRegistry(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Task ReportHeartbeatAsync(string shardId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _heartbeats[shardId] = _timeProvider.GetUtcNow().Add(ttl);
        return Task.CompletedTask;
    }

    public Task RemoveHeartbeatAsync(string shardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _heartbeats.TryRemove(shardId, out _);
        return Task.CompletedTask;
    }

    public Task<bool> IsShardHealthyAsync(string shardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();

        // If no shards have ever reported heartbeats (e.g. static config / unit test without hosted service),
        // treat configured shards as healthy so standalone Directory setups still work out-of-the-box.
        if (_heartbeats.IsEmpty)
            return Task.FromResult(true);

        if (_heartbeats.TryGetValue(shardId, out var expiresAt))
            return Task.FromResult(expiresAt > now);

        return Task.FromResult(false);
    }

    public Task<IReadOnlySet<string>> GetHealthyShardsAsync(IEnumerable<string> candidateShardIds, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var candidates = candidateShardIds as string[] ?? candidateShardIds.ToArray();
        if (_heartbeats.IsEmpty)
            return Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(candidates, StringComparer.Ordinal));

        var now = _timeProvider.GetUtcNow();
        var healthy = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in candidates)
        {
            if (_heartbeats.TryGetValue(id, out var exp) && exp > now)
                healthy.Add(id);
        }
        return Task.FromResult<IReadOnlySet<string>>(healthy);
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var kvp in _heartbeats)
        {
            if (kvp.Value.ExpiresAtIfAny(now) && _heartbeats.TryRemove(kvp))
                removed++;
        }
        return removed;
    }
}

file static class DateTimeOffsetExtensions
{
    public static bool ExpiresAtIfAny(this DateTimeOffset expiresAt, DateTimeOffset now) => expiresAt <= now;
}
