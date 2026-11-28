using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisGameEventStore : IGameEventStore
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisGameEventStore> _logger;

    // Idempotent append: only adds if no entry exists at this score (revision).
    // KEYS[1] = events sorted set key
    // ARGV[1] = JSON payload, ARGV[2] = revision (score), ARGV[3] = TTL seconds (0 = no TTL)
    private static readonly string AppendEventsScript = @"
local added = redis.call('ZADD', KEYS[1], 'NX', tonumber(ARGV[2]), ARGV[1])
if tonumber(ARGV[3]) > 0 then
    redis.call('EXPIRE', KEYS[1], tonumber(ARGV[3]))
end
return added
";

    public RedisGameEventStore(IConnectionMultiplexer redis, ILogger<RedisGameEventStore> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task AppendEventsAsync(Guid gameId, long revision, IReadOnlyList<GameEvent> events, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var record = new GameEventRecord(revision, events);
        var json = JsonSerializer.Serialize(record);
        var key = RedisKeys.GameEvents(gameId);
        var ttlSeconds = ttl.HasValue ? (long)Math.Ceiling(ttl.Value.TotalSeconds) : 0;

        var result = (int)await _db.ScriptEvaluateAsync(
            AppendEventsScript,
            new RedisKey[] { key },
            new RedisValue[] { json, revision, ttlSeconds }).ConfigureAwait(false);

        if (result == 0)
            _logger.LogWarning("Duplicate event append skipped for game {GameId} at revision {Revision}", gameId, revision);
        else
            _logger.LogDebug("Appended {Count} event(s) for game {GameId} at revision {Revision}", events.Count, gameId, revision);
    }

    public async Task<IReadOnlyList<GameEventRecord>> GetEventsAsync(Guid gameId, long fromRevision, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var key = RedisKeys.GameEvents(gameId);
        var values = await _db.SortedSetRangeByScoreAsync(key, fromRevision, double.PositiveInfinity).ConfigureAwait(false);

        if (values.Length == 0) return Array.Empty<GameEventRecord>();

        var records = new List<GameEventRecord>(values.Length);
        foreach (var value in values)
        {
            if (value.IsNullOrEmpty) continue;
            try
            {
                var record = JsonSerializer.Deserialize<GameEventRecord>((string)value!);
                if (record != null)
                {
                    records.Add(record);
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize GameEventRecord for game {GameId} — data may be corrupt", gameId);
            }
        }
        return records;
    }

    public async Task DeleteEventsAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyDeleteAsync(RedisKeys.GameEvents(gameId)).ConfigureAwait(false);
        _logger.LogDebug("Events deleted for game {GameId}", gameId);
    }
}
