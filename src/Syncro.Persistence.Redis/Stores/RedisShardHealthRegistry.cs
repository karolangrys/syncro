using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisShardHealthRegistry : IShardHealthRegistry
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisShardHealthRegistry> _logger;

    public RedisShardHealthRegistry(IConnectionMultiplexer redis, ILogger<RedisShardHealthRegistry> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task ReportHeartbeatAsync(string shardId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var batch = _db.CreateBatch();
        var hbTask = batch.StringSetAsync(RedisKeys.ShardHeartbeat(shardId), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ttl);
        var knownTask = batch.SetAddAsync(RedisKeys.KnownShards, shardId);
        batch.Execute();
        await Task.WhenAll(hbTask, knownTask).ConfigureAwait(false);
        _logger.LogTrace("Heartbeat reported for shard {ShardId} (TTL: {Ttl})", shardId, ttl);
    }

    public async Task RemoveHeartbeatAsync(string shardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyDeleteAsync(RedisKeys.ShardHeartbeat(shardId)).ConfigureAwait(false);
        _logger.LogInformation("Heartbeat removed for shutting-down shard {ShardId}", shardId);
    }

    public async Task<bool> IsShardHealthyAsync(string shardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var exists = await _db.KeyExistsAsync(RedisKeys.ShardHeartbeat(shardId)).ConfigureAwait(false);
        if (exists) return true;

        // If no shard has ever registered in this Redis instance (e.g. cold boot before first shard starts),
        // avoid blocking initial lobby creation until heartbeats begin arriving.
        var anyKnown = await _db.SetLengthAsync(RedisKeys.KnownShards).ConfigureAwait(false);
        return anyKnown == 0;
    }

    public async Task<IReadOnlySet<string>> GetHealthyShardsAsync(IEnumerable<string> candidateShardIds, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var candidates = candidateShardIds as string[] ?? candidateShardIds.ToArray();
        if (candidates.Length == 0)
            return new HashSet<string>(StringComparer.Ordinal);

        var keys = candidates.Select(id => (RedisKey)RedisKeys.ShardHeartbeat(id)).ToArray();
        var values = await _db.StringGetAsync(keys).ConfigureAwait(false);

        var healthy = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Length; i++)
        {
            if (!values[i].IsNull)
                healthy.Add(candidates[i]);
        }

        if (healthy.Count > 0)
            return healthy;

        var anyKnown = await _db.SetLengthAsync(RedisKeys.KnownShards).ConfigureAwait(false);
        if (anyKnown == 0)
            return new HashSet<string>(candidates, StringComparer.Ordinal);

        return healthy;
    }
}
