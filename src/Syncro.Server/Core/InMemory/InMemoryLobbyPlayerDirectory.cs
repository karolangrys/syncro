using System.Collections.Concurrent;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryLobbyPlayerDirectory : ILobbyPlayerDirectory, IStaleEntryCleanable
{
    private sealed class LobbyRoster
    {
        public readonly object SyncRoot = new();
        public readonly Dictionary<string, LobbyPlayer> Players = new(StringComparer.Ordinal);
        public readonly List<string> Order = new();
        public DateTimeOffset ExpiresAt;
    }

    private readonly ConcurrentDictionary<Guid, LobbyRoster> _lobbies = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryLobbyPlayerDirectory() : this(TimeProvider.System) { }

    public InMemoryLobbyPlayerDirectory(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    private LobbyRoster GetOrCreate(Guid lobbyId, TimeSpan? ttl = null)
    {
        var now = _timeProvider.GetUtcNow();
        var roster = _lobbies.GetOrAdd(lobbyId, _ => new LobbyRoster
        {
            ExpiresAt = now.Add(ttl ?? SyncroDefaults.LobbyTtl)
        });

        if (ttl.HasValue)
        {
            lock (roster.SyncRoot)
            {
                roster.ExpiresAt = now.Add(ttl.Value);
            }
        }

        return roster;
    }

    private bool TryGetActive(Guid lobbyId, out LobbyRoster roster)
    {
        if (_lobbies.TryGetValue(lobbyId, out var found))
        {
            lock (found.SyncRoot)
            {
                if (found.ExpiresAt > _timeProvider.GetUtcNow())
                {
                    roster = found;
                    return true;
                }
            }
            _lobbies.TryRemove(lobbyId, out _);
        }

        roster = null!;
        return false;
    }

    public Task AddPlayerAsync(Guid lobbyId, LobbyPlayer player, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var roster = GetOrCreate(lobbyId, ttl);
        lock (roster.SyncRoot)
        {
            if (!roster.Players.ContainsKey(player.PlayerId))
                roster.Order.Add(player.PlayerId);
            roster.Players[player.PlayerId] = player;
        }
        return Task.CompletedTask;
    }

    public Task<LobbyPlayer?> GetPlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.FromResult<LobbyPlayer?>(null);

        lock (roster.SyncRoot)
        {
            roster.Players.TryGetValue(playerId, out var player);
            return Task.FromResult(player);
        }
    }

    public Task RemovePlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.CompletedTask;

        lock (roster.SyncRoot)
        {
            if (roster.Players.Remove(playerId))
                roster.Order.Remove(playerId);
        }
        return Task.CompletedTask;
    }

    public Task UpdatePlayerRoleAsync(Guid lobbyId, string playerId, LobbyPlayerRole role, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.CompletedTask;

        lock (roster.SyncRoot)
        {
            if (roster.Players.TryGetValue(playerId, out var existing))
                roster.Players[playerId] = existing with { Role = role };
        }
        return Task.CompletedTask;
    }

    public Task UpdatePlayerHostAsync(Guid lobbyId, string playerId, bool isHost, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.CompletedTask;

        lock (roster.SyncRoot)
        {
            if (roster.Players.TryGetValue(playerId, out var existing))
                roster.Players[playerId] = existing with { IsHost = isHost };
        }
        return Task.CompletedTask;
    }

    public Task UpdatePlayerReadyAsync(Guid lobbyId, string playerId, bool isReady, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.CompletedTask;

        lock (roster.SyncRoot)
        {
            if (roster.Players.TryGetValue(playerId, out var existing))
                roster.Players[playerId] = existing with { IsReady = isReady };
        }
        return Task.CompletedTask;
    }

    public Task ResetAllRolesToPlayingAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.CompletedTask;

        lock (roster.SyncRoot)
        {
            foreach (var key in roster.Order)
            {
                if (roster.Players.TryGetValue(key, out var p))
                    roster.Players[key] = p with { Role = LobbyPlayerRole.Playing, IsReady = false };
            }
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LobbyPlayer>> GetPlayersAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!TryGetActive(lobbyId, out var roster))
            return Task.FromResult<IReadOnlyList<LobbyPlayer>>(Array.Empty<LobbyPlayer>());

        lock (roster.SyncRoot)
        {
            var result = new List<LobbyPlayer>(roster.Order.Count);
            foreach (var id in roster.Order)
            {
                if (roster.Players.TryGetValue(id, out var p))
                    result.Add(p);
            }
            return Task.FromResult<IReadOnlyList<LobbyPlayer>>(result);
        }
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var (lobbyId, roster) in _lobbies)
        {
            bool expired;
            lock (roster.SyncRoot)
            {
                expired = roster.ExpiresAt <= now;
            }
            if (expired && _lobbies.TryRemove(lobbyId, out _))
                removed++;
        }
        return removed;
    }
}
