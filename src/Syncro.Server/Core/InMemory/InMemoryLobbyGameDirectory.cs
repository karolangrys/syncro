using System.Collections.Concurrent;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryLobbyGameDirectory : ILobbyGameDirectory, IStaleEntryCleanable
{
    private sealed class LobbyGameBucket
    {
        public readonly object SyncRoot = new();
        public readonly List<LobbyGameInfo> Games = new();
        public ActiveLobbyGame? ActiveGame;
        public DateTimeOffset ExpiresAt;
    }

    private readonly ConcurrentDictionary<Guid, LobbyGameBucket> _buckets = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryLobbyGameDirectory() : this(TimeProvider.System) { }

    public InMemoryLobbyGameDirectory(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    private LobbyGameBucket GetOrCreate(Guid lobbyId, TimeSpan? ttl = null)
    {
        var now = _timeProvider.GetUtcNow();
        var bucket = _buckets.GetOrAdd(lobbyId, _ => new LobbyGameBucket
        {
            ExpiresAt = now.Add(ttl ?? SyncroDefaults.LobbyTtl)
        });

        if (ttl.HasValue)
        {
            lock (bucket.SyncRoot)
            {
                bucket.ExpiresAt = now.Add(ttl.Value);
            }
        }

        return bucket;
    }

    private bool TryGetActive(Guid lobbyId, out LobbyGameBucket bucket)
    {
        if (_buckets.TryGetValue(lobbyId, out var found))
        {
            lock (found.SyncRoot)
            {
                if (found.ExpiresAt > _timeProvider.GetUtcNow())
                {
                    bucket = found;
                    return true;
                }
            }
            _buckets.TryRemove(lobbyId, out _);
        }

        bucket = null!;
        return false;
    }

    public Task AddGameAsync(Guid lobbyId, LobbyGameInfo game, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var bucket = GetOrCreate(lobbyId, ttl);
        lock (bucket.SyncRoot)
        {
            bucket.Games.Add(game);
        }
        return Task.CompletedTask;
    }

    public Task SetActiveGameAsync(Guid lobbyId, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var bucket = GetOrCreate(lobbyId, ttl);
        lock (bucket.SyncRoot)
        {
            bucket.ActiveGame = activeGame;
        }
        return Task.CompletedTask;
    }

    public Task AddAndSetActiveGameAsync(Guid lobbyId, LobbyGameInfo game, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var bucket = GetOrCreate(lobbyId, ttl);
        lock (bucket.SyncRoot)
        {
            bucket.Games.Add(game);
            bucket.ActiveGame = activeGame;
        }
        return Task.CompletedTask;
    }

    public Task<LobbyGamesSnapshot> GetSnapshotAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var bucket))
            return Task.FromResult(new LobbyGamesSnapshot(lobbyId, null, Array.Empty<LobbyGameInfo>()));

        lock (bucket.SyncRoot)
        {
            return Task.FromResult(new LobbyGamesSnapshot(lobbyId, bucket.ActiveGame, bucket.Games.ToList()));
        }
    }

    public Task UpdateGameStatusAsync(Guid lobbyId, Guid gameId, SyncroGameStatus status, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var bucket))
            return Task.CompletedTask;

        lock (bucket.SyncRoot)
        {
            var idx = bucket.Games.FindIndex(g => g.GameId == gameId);
            if (idx >= 0)
                bucket.Games[idx] = bucket.Games[idx] with { Status = status };

            if (bucket.ActiveGame is not null && bucket.ActiveGame.GameId == gameId)
                bucket.ActiveGame = bucket.ActiveGame with { Status = status };
        }
        return Task.CompletedTask;
    }

    public Task ClearActiveGameAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var bucket))
            return Task.CompletedTask;

        lock (bucket.SyncRoot)
        {
            bucket.ActiveGame = null;
        }
        return Task.CompletedTask;
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var (lobbyId, bucket) in _buckets)
        {
            bool expired;
            lock (bucket.SyncRoot)
            {
                expired = bucket.ExpiresAt <= now;
            }
            if (expired && _buckets.TryRemove(lobbyId, out _))
                removed++;
        }
        return removed;
    }
}
