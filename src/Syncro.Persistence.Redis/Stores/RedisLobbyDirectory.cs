using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisLobbyDirectory : ILobbyDirectory, ILobbyHostStore, ILobbyRoutingStore, IInviteCodeStore
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisLobbyDirectory> _logger;

    private static readonly string SetHostScript = @"
local ttl = redis.call('TTL', KEYS[1])
if ttl == -2 then return 0 end
if ttl == -1 then ttl = tonumber(ARGV[2]) end
redis.call('SET', KEYS[1], ARGV[1], 'EX', ttl)
return 1
";

    // Redis Cluster safe: only touches keys sharing the {lobbyId} hash slot and returns
    // the invite code so the caller can refresh syncro:invite:{code} in its own slot.
    private static readonly string RefreshTtlScript = @"
local ttl = tonumber(ARGV[1])
local exists = redis.call('EXISTS', KEYS[1])
if exists == 0 then return nil end
for i = 1, #KEYS do
    redis.call('EXPIRE', KEYS[i], ttl)
end
return redis.call('GET', KEYS[4])
";

    public RedisLobbyDirectory(IConnectionMultiplexer redis, ILogger<RedisLobbyDirectory> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task<string?> GetServerBaseUrlAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return (string?)await _db.StringGetAsync(RedisKeys.LobbyServer(lobbyId)).ConfigureAwait(false);
    }

    public async Task<string?> GetServerIdAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return (string?)await _db.StringGetAsync(RedisKeys.LobbyServerId(lobbyId)).ConfigureAwait(false);
    }

    public async Task<(string? BaseUrl, string? ServerId)> GetLobbyServerInfoAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var results = await _db.StringGetAsync(
        [
            RedisKeys.LobbyServer(lobbyId),
            RedisKeys.LobbyServerId(lobbyId),
        ]).ConfigureAwait(false);
        return ((string?)results[0], (string?)results[1]);
    }

    public async Task UpdateLobbyServerAsync(Guid lobbyId, string serverId, string serverBaseUrl, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var batch = _db.CreateBatch();
        var t1 = batch.StringSetAsync(RedisKeys.LobbyServer(lobbyId), serverBaseUrl, ttl);
        var t2 = batch.StringSetAsync(RedisKeys.LobbyServerId(lobbyId), serverId, ttl);
        batch.Execute();
        await Task.WhenAll(t1, t2).ConfigureAwait(false);
        _logger.LogInformation("Lobby {LobbyId} re-routed to shard {ServerId} ({BaseUrl})", lobbyId, serverId, serverBaseUrl);
    }

    public async Task<string?> GetHostAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return (string?)await _db.StringGetAsync(RedisKeys.LobbyHost(lobbyId)).ConfigureAwait(false);
    }

    public async Task<string?> GetInviteCodeAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return (string?)await _db.StringGetAsync(RedisKeys.LobbyInvite(lobbyId)).ConfigureAwait(false);
    }

    public async Task CreateLobbyAsync(Guid lobbyId, string hostPlayerId, string serverId, string serverBaseUrl, string inviteCode, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var normalizedCode = inviteCode.ToUpperInvariant();
        var batch = _db.CreateBatch();
        var t1 = batch.StringSetAsync(RedisKeys.LobbyServer(lobbyId), serverBaseUrl, ttl);
        var t2 = batch.StringSetAsync(RedisKeys.LobbyServerId(lobbyId), serverId, ttl);
        var t3 = batch.StringSetAsync(RedisKeys.LobbyHost(lobbyId), hostPlayerId, ttl);
        var t4 = batch.StringSetAsync(RedisKeys.LobbyInvite(lobbyId), normalizedCode, ttl);
        var t5 = batch.StringSetAsync(RedisKeys.InviteCode(normalizedCode), lobbyId.ToString(), ttl);
        batch.Execute();
        await Task.WhenAll(t1, t2, t3, t4, t5).ConfigureAwait(false);
        _logger.LogDebug("Lobby {LobbyId} created in Redis for host {HostPlayerId}", lobbyId, hostPlayerId);
    }

    public async Task<Guid?> GetLobbyByInviteCodeAsync(string inviteCode, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var lobbyIdStr = (string?)await _db.StringGetAsync(RedisKeys.InviteCode(inviteCode.ToUpperInvariant())).ConfigureAwait(false);
        if (lobbyIdStr == null) return null;
        return Guid.TryParse(lobbyIdStr, out var lobbyId) ? lobbyId : null;
    }

    private static readonly long FallbackHostTtlSeconds = (long)TimeSpan.FromHours(24).TotalSeconds;

    public async Task SetHostAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = (int)await _db.ScriptEvaluateAsync(
            SetHostScript,
            new RedisKey[] { RedisKeys.LobbyHost(lobbyId) },
            new RedisValue[] { playerId, FallbackHostTtlSeconds }).ConfigureAwait(false);
        if (result == 0)
            _logger.LogWarning("SetHost: lobby {LobbyId} host key not found — lobby may have expired", lobbyId);
    }

    public async Task RefreshTtlAsync(Guid lobbyId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var ttlSeconds = Math.Max(1L, (long)Math.Ceiling(ttl.TotalSeconds));
        var keys = new RedisKey[]
        {
            RedisKeys.LobbyServer(lobbyId),       // KEYS[1] — existence check + TTL
            RedisKeys.LobbyServerId(lobbyId),      // KEYS[2]
            RedisKeys.LobbyHost(lobbyId),          // KEYS[3]
            RedisKeys.LobbyInvite(lobbyId),        // KEYS[4] — Lua reads invite code value from here
            RedisKeys.LobbyGames(lobbyId),         // KEYS[5]
            RedisKeys.LobbyActive(lobbyId),        // KEYS[6]
            RedisKeys.LobbyPlayers(lobbyId),       // KEYS[7]
            RedisKeys.LobbyPlayersOrder(lobbyId),  // KEYS[8]
            RedisKeys.LobbyBans(lobbyId),          // KEYS[9]
        };
        var args = new RedisValue[] { ttlSeconds };
        var result = await _db.ScriptEvaluateAsync(RefreshTtlScript, keys, args).ConfigureAwait(false);
        if (result.IsNull)
        {
            _logger.LogWarning("RefreshTtl: lobby {LobbyId} not found", lobbyId);
            return;
        }

        var inviteCode = (string?)result;
        if (!string.IsNullOrEmpty(inviteCode))
            await _db.KeyExpireAsync(RedisKeys.InviteCode(inviteCode), TimeSpan.FromSeconds(ttlSeconds)).ConfigureAwait(false);

        _logger.LogDebug("Lobby {LobbyId} TTL refreshed to {Ttl}", lobbyId, ttl);
    }
}
