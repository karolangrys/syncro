using System.Collections.Concurrent;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryGameEventStore : IGameEventStore, IStaleEntryCleanable
{
    private sealed class EventBucket
    {
        public readonly object SyncRoot = new();
        public readonly SortedDictionary<long, GameEventRecord> Records = new();
        public DateTimeOffset? ExpiresAt;
    }

    private readonly ConcurrentDictionary<Guid, EventBucket> _store = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryGameEventStore() : this(TimeProvider.System) { }

    public InMemoryGameEventStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Task AppendEventsAsync(Guid gameId, long revision, IReadOnlyList<GameEvent> events, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();
        var clonedEvents = events
            .Select(e => e.Payload.HasValue ? e with { Payload = e.Payload.Value.Clone() } : e)
            .ToArray();

        var bucket = _store.GetOrAdd(gameId, _ => new EventBucket());
        lock (bucket.SyncRoot)
        {
            if (bucket.ExpiresAt.HasValue && bucket.ExpiresAt.Value <= now)
                bucket.Records.Clear();

            bucket.Records.TryAdd(revision, new GameEventRecord(revision, clonedEvents));
            if (ttl.HasValue)
                bucket.ExpiresAt = now.Add(ttl.Value);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GameEventRecord>> GetEventsAsync(Guid gameId, long fromRevision, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_store.TryGetValue(gameId, out var bucket))
        {
            lock (bucket.SyncRoot)
            {
                if (bucket.ExpiresAt.HasValue && bucket.ExpiresAt.Value <= _timeProvider.GetUtcNow())
                {
                    _store.TryRemove(gameId, out _);
                    return Task.FromResult<IReadOnlyList<GameEventRecord>>(Array.Empty<GameEventRecord>());
                }

                return Task.FromResult<IReadOnlyList<GameEventRecord>>(
                    bucket.Records.Values.Where(r => r.Revision >= fromRevision).ToList());
            }
        }
        return Task.FromResult<IReadOnlyList<GameEventRecord>>(Array.Empty<GameEventRecord>());
    }

    public Task DeleteEventsAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _store.TryRemove(gameId, out _);
        return Task.CompletedTask;
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var (gameId, bucket) in _store)
        {
            bool expired;
            lock (bucket.SyncRoot)
            {
                expired = bucket.ExpiresAt.HasValue && bucket.ExpiresAt.Value <= now;
            }
            if (expired && _store.TryRemove(gameId, out _))
                removed++;
        }
        return removed;
    }
}
