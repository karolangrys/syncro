using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisGameStateStore : IGameStateStore
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisGameStateStore> _logger;

    // Field name bound to RedisKeys.LuaFields.Revision (= nameof(GameState.Revision)).
    // WARNING: Changing [JsonPropertyName] on GameState.Revision is a breaking change for existing Redis data.
    // KEYS[1] = game state key
    // ARGV[1] = new JSON, ARGV[2] = expected revision (new state's revision), ARGV[3] = TTL seconds (0 = no TTL)
    private static readonly string SaveWithCasScript = $@"
local current = redis.call('GET', KEYS[1])
if current then
    local ok, state = pcall(cjson.decode, current)
    if not ok or not state.{RedisKeys.LuaFields.Revision} or tonumber(state.{RedisKeys.LuaFields.Revision}) >= tonumber(ARGV[2]) then
        return 0
    end
end
if tonumber(ARGV[3]) > 0 then
    redis.call('SET', KEYS[1], ARGV[1], 'EX', tonumber(ARGV[3]))
else
    redis.call('SET', KEYS[1], ARGV[1])
end
return 1
";

    public RedisGameStateStore(IConnectionMultiplexer redis, ILogger<RedisGameStateStore> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task<bool> SaveAsync(GameState state, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(state);
        var ttlSeconds = ttl.HasValue ? (long)Math.Ceiling(ttl.Value.TotalSeconds) : 0;
        var keys = new RedisKey[] { RedisKeys.GameState(state.GameId) };
        var args = new RedisValue[] { json, state.Revision, ttlSeconds };
        var result = (int)await _db.ScriptEvaluateAsync(SaveWithCasScript, keys, args).ConfigureAwait(false);
        if (result == 0)
        {
            _logger.LogWarning("CAS conflict saving GameState {GameId} at revision {Revision} — stale write skipped",
                state.GameId, state.Revision);
            return false;
        }
        _logger.LogDebug("Game state saved for {GameId}, revision {Revision}", state.GameId, state.Revision);
        return true;
    }

    public async Task<GameState?> LoadAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var json = await _db.StringGetAsync(RedisKeys.GameState(gameId)).ConfigureAwait(false);
        if (json.IsNullOrEmpty) return null;
        try
        {
            var state = JsonSerializer.Deserialize<GameState>((string)json!);
            return state is not null ? state with { Data = state.Data.Clone() } : null;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize GameState {GameId} — data may be corrupt", gameId);
            return null;
        }
    }

    public async Task DeleteAsync(Guid gameId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyDeleteAsync(RedisKeys.GameState(gameId)).ConfigureAwait(false);
        _logger.LogDebug("Game state deleted for {GameId}", gameId);
    }

    public async Task SetTtlAsync(Guid gameId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyExpireAsync(RedisKeys.GameState(gameId), ttl).ConfigureAwait(false);
    }
}
