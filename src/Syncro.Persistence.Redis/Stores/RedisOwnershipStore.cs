using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisOwnershipStore : IOwnershipStore
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisOwnershipStore> _logger;

    // Single round-trip acquire-or-renew: acquires if free, or extends TTL if already owned by ARGV[1].
    // KEYS[1] = owner key, ARGV[1] = instanceId, ARGV[2] = ttl in seconds
    private static readonly string AcquireOrRenewScript = @"
local current = redis.call('GET', KEYS[1])
if not current or current == ARGV[1] then
    redis.call('SET', KEYS[1], ARGV[1], 'EX', tonumber(ARGV[2]))
    return 1
end
return 0
";

    // Atomically delete ownership key only if this instance is the current owner.
    private static readonly string ReleaseIfOwnerScript = @"
if redis.call('GET', KEYS[1]) == ARGV[1] then
    return redis.call('DEL', KEYS[1])
end
return 0
";

    public RedisOwnershipStore(IConnectionMultiplexer redis, ILogger<RedisOwnershipStore> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task<bool> TryAcquireAsync(Guid lobbyId, string instanceId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var ttlSeconds = Math.Max(1L, (long)Math.Ceiling(ttl.TotalSeconds));
        var result = (long)await _db.ScriptEvaluateAsync(
            AcquireOrRenewScript,
            new RedisKey[] { RedisKeys.LobbyOwner(lobbyId) },
            new RedisValue[] { instanceId, ttlSeconds }).ConfigureAwait(false);

        var acquired = result == 1;
        if (acquired)
            _logger.LogDebug("Redis ownership acquired/renewed for lobby {LobbyId} by {InstanceId}", lobbyId, instanceId);
        else
            _logger.LogDebug("Redis ownership denied for lobby {LobbyId} — held by another instance", lobbyId);
        return acquired;
    }

    public async Task<string?> GetOwnerAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return (string?)await _db.StringGetAsync(RedisKeys.LobbyOwner(lobbyId)).ConfigureAwait(false);
    }

    public async Task<bool> IsOwnerAsync(Guid lobbyId, string instanceId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var owner = await GetOwnerAsync(lobbyId, ct).ConfigureAwait(false);
        return owner == instanceId;
    }

    public async Task ReleaseAsync(Guid lobbyId, string instanceId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.ScriptEvaluateAsync(
            ReleaseIfOwnerScript,
            new RedisKey[] { RedisKeys.LobbyOwner(lobbyId) },
            new RedisValue[] { instanceId }).ConfigureAwait(false);
        _logger.LogDebug("Redis ownership released for lobby {LobbyId} by {InstanceId}", lobbyId, instanceId);
    }
}
