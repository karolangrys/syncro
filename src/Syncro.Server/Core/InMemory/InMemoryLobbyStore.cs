using System.Collections.Concurrent;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryLobbyStore :
    ILobbyDirectory,
    ILobbyHostStore,
    ILobbyRoutingStore,
    IInviteCodeStore,
    IStaleEntryCleanable
{
    private sealed record LobbyRecord(
        string HostPlayerId,
        string ServerId,
        string ServerBaseUrl,
        string InviteCode,
        DateTimeOffset ExpiresAt);

    private readonly ConcurrentDictionary<Guid, LobbyRecord> _lobbies = new();
    private readonly ConcurrentDictionary<string, (Guid LobbyId, DateTimeOffset ExpiresAt)> _invites = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _timeProvider;

    public InMemoryLobbyStore() : this(TimeProvider.System) { }

    public InMemoryLobbyStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    private bool TryGetActive(Guid lobbyId, out LobbyRecord record)
    {
        if (_lobbies.TryGetValue(lobbyId, out var found))
        {
            if (found.ExpiresAt > _timeProvider.GetUtcNow())
            {
                record = found;
                return true;
            }
            _lobbies.TryRemove(lobbyId, out _);
            _invites.TryRemove(found.InviteCode, out _);
        }

        record = null!;
        return false;
    }

    public Task CreateLobbyAsync(
        Guid lobbyId,
        string hostPlayerId,
        string serverId,
        string serverBaseUrl,
        string inviteCode,
        TimeSpan ttl,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        var normalizedCode = inviteCode.ToUpperInvariant();
        _lobbies[lobbyId] = new LobbyRecord(hostPlayerId, serverId, serverBaseUrl, normalizedCode, expiresAt);
        _invites[normalizedCode] = (lobbyId, expiresAt);
        return Task.CompletedTask;
    }

    public Task RefreshTtlAsync(Guid lobbyId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        while (_lobbies.TryGetValue(lobbyId, out var existing))
        {
            var updated = existing with { ExpiresAt = expiresAt };
            if (_lobbies.TryUpdate(lobbyId, updated, existing))
            {
                _invites[existing.InviteCode] = (lobbyId, expiresAt);
                break;
            }
        }
        return Task.CompletedTask;
    }

    public Task<string?> GetHostAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(TryGetActive(lobbyId, out var r) ? r.HostPlayerId : null);
    }

    public Task SetHostAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        while (_lobbies.TryGetValue(lobbyId, out var existing))
        {
            if (_lobbies.TryUpdate(lobbyId, existing with { HostPlayerId = playerId }, existing))
                return Task.CompletedTask;
        }
        // Fallback for unit tests that set host without calling CreateLobbyAsync first
        _lobbies[lobbyId] = new LobbyRecord(playerId, string.Empty, string.Empty, string.Empty, _timeProvider.GetUtcNow().AddHours(24));
        return Task.CompletedTask;
    }

    public Task<string?> GetServerBaseUrlAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(TryGetActive(lobbyId, out var r) && !string.IsNullOrEmpty(r.ServerBaseUrl) ? r.ServerBaseUrl : null);
    }

    public Task<string?> GetServerIdAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(TryGetActive(lobbyId, out var r) && !string.IsNullOrEmpty(r.ServerId) ? r.ServerId : null);
    }

    public Task<(string? BaseUrl, string? ServerId)> GetLobbyServerInfoAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (TryGetActive(lobbyId, out var r) && !string.IsNullOrEmpty(r.ServerBaseUrl))
            return Task.FromResult<(string?, string?)>((r.ServerBaseUrl, string.IsNullOrEmpty(r.ServerId) ? null : r.ServerId));
        return Task.FromResult<(string?, string?)>((null, null));
    }

    public Task UpdateLobbyServerAsync(Guid lobbyId, string serverId, string serverBaseUrl, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var expiresAt = _timeProvider.GetUtcNow().Add(ttl);
        while (_lobbies.TryGetValue(lobbyId, out var existing))
        {
            var updated = existing with { ServerId = serverId, ServerBaseUrl = serverBaseUrl, ExpiresAt = expiresAt };
            if (_lobbies.TryUpdate(lobbyId, updated, existing))
            {
                if (!string.IsNullOrEmpty(existing.InviteCode))
                    _invites[existing.InviteCode] = (lobbyId, expiresAt);
                return Task.CompletedTask;
            }
        }
        _lobbies[lobbyId] = new LobbyRecord(string.Empty, serverId, serverBaseUrl, string.Empty, expiresAt);
        return Task.CompletedTask;
    }

    public Task<string?> GetInviteCodeAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(TryGetActive(lobbyId, out var r) && !string.IsNullOrEmpty(r.InviteCode) ? r.InviteCode : null);
    }

    public Task<Guid?> GetLobbyByInviteCodeAsync(string inviteCode, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_invites.TryGetValue(inviteCode, out var entry))
        {
            if (entry.ExpiresAt > _timeProvider.GetUtcNow() && TryGetActive(entry.LobbyId, out _))
                return Task.FromResult<Guid?>(entry.LobbyId);
            _invites.TryRemove(inviteCode, out _);
        }
        return Task.FromResult<Guid?>(null);
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var (lobbyId, record) in _lobbies)
        {
            if (record.ExpiresAt <= now && _lobbies.TryRemove(lobbyId, out _))
            {
                if (!string.IsNullOrEmpty(record.InviteCode))
                    _invites.TryRemove(record.InviteCode, out _);
                removed++;
            }
        }
        foreach (var (code, entry) in _invites)
        {
            if (entry.ExpiresAt <= now)
                _invites.TryRemove(code, out _);
        }
        return removed;
    }
}
