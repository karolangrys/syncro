using System.Collections.Concurrent;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryGameStateStore : IGameStateStore, IStaleEntryCleanable
{
    private readonly record struct Entry(GameState State, DateTimeOffset? ExpiresAt);

    private readonly ConcurrentDictionary<Guid, Entry> _store = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryGameStateStore() : this(TimeProvider.System) { }

    public InMemoryGameStateStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Task<bool> SaveAsync(GameState state, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();
        var cloned = state with { Data = state.Data.Clone() };
        var expiresAt = ttl.HasValue ? now.Add(ttl.Value) : (DateTimeOffset?)null;
        var next = new Entry(cloned, expiresAt);

        while (true)
        {
            if (_store.TryGetValue(state.GameId, out var existing))
            {
                var isExpired = existing.ExpiresAt.HasValue && existing.ExpiresAt.Value <= now;
                if (!isExpired && state.Revision <= existing.State.Revision)
                    return Task.FromResult(false);

                if (_store.TryUpdate(state.GameId, next, existing))
                    return Task.FromResult(true);
            }
            else
            {
                if (_store.TryAdd(state.GameId, next))
                    return Task.FromResult(true);
            }
        }
    }

    public Task<GameState?> LoadAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_store.TryGetValue(gameId, out var entry))
        {
            if (!entry.ExpiresAt.HasValue || entry.ExpiresAt.Value > _timeProvider.GetUtcNow())
                return Task.FromResult<GameState?>(entry.State with { Data = entry.State.Data.Clone() });

            _store.TryRemove(KeyValuePair.Create(gameId, entry));
        }
        return Task.FromResult<GameState?>(null);
    }

    public Task DeleteAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _store.TryRemove(gameId, out _);
        return Task.CompletedTask;
    }

    public Task SetTtlAsync(Guid gameId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        while (_store.TryGetValue(gameId, out var existing))
        {
            if (_store.TryUpdate(gameId, existing with { ExpiresAt = expiresAt }, existing))
                break;
        }
        return Task.CompletedTask;
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var kvp in _store)
        {
            if (kvp.Value.ExpiresAt.HasValue && kvp.Value.ExpiresAt.Value <= now && _store.TryRemove(kvp))
                removed++;
        }
        return removed;
    }
}
