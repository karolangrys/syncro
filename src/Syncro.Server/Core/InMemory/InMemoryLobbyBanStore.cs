using System.Collections.Concurrent;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryLobbyBanStore : ILobbyBanStore, IStaleEntryCleanable
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, DateTimeOffset>> _bans = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryLobbyBanStore() : this(TimeProvider.System) { }

    public InMemoryLobbyBanStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Task BanPlayerAsync(Guid lobbyId, string playerId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var lobbyBans = _bans.GetOrAdd(lobbyId, _ => new ConcurrentDictionary<string, DateTimeOffset>(StringComparer.Ordinal));
        lobbyBans[playerId] = _timeProvider.GetUtcNow().Add(ttl);
        return Task.CompletedTask;
    }

    public Task<bool> IsPlayerBannedAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_bans.TryGetValue(lobbyId, out var lobbyBans) && lobbyBans.TryGetValue(playerId, out var expiresAt))
        {
            if (expiresAt > _timeProvider.GetUtcNow())
                return Task.FromResult(true);

            lobbyBans.TryRemove(playerId, out _);
        }
        return Task.FromResult(false);
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var (lobbyId, lobbyBans) in _bans)
        {
            foreach (var (playerId, expiresAt) in lobbyBans)
            {
                if (expiresAt <= now && lobbyBans.TryRemove(playerId, out _))
                    removed++;
            }
            if (lobbyBans.IsEmpty)
                _bans.TryRemove(lobbyId, out _);
        }
        return removed;
    }
}
