using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisLobbyGameDirectory : ILobbyGameDirectory
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisLobbyGameDirectory> _logger;

    private static readonly string GameIdField = RedisKeys.LuaFields.GameId;
    private static readonly string StatusField = RedisKeys.LuaFields.Status;

    // Field names are defined via RedisKeys.LuaFields (bound to nameof() of the corresponding record properties).
    // WARNING: Changing [JsonPropertyName] on these properties is a breaking change for existing Redis data.
    // KEYS[1] = active game key, KEYS[2] = games hash key
    // ARGV[1] = gameId, ARGV[2] = new status string
    private static readonly string UpdateGameStatusScript = $@"
local activeRaw = redis.call('GET', KEYS[1])
if activeRaw then
    local ok, active = pcall(cjson.decode, activeRaw)
    if ok and active.{GameIdField} == ARGV[1] then
        active.{StatusField} = ARGV[2]
        redis.call('SET', KEYS[1], cjson.encode(active), 'KEEPTTL')
    end
end
local raw = redis.call('HGET', KEYS[2], ARGV[1])
if raw then
    local ok, entry = pcall(cjson.decode, raw)
    if ok then
        entry.{StatusField} = ARGV[2]
        redis.call('HSET', KEYS[2], ARGV[1], cjson.encode(entry))
    end
end
return 1
";

    public RedisLobbyGameDirectory(IConnectionMultiplexer redis, ILogger<RedisLobbyGameDirectory> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task AddGameAsync(Guid lobbyId, LobbyGameInfo game, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(game);
        var batch = _db.CreateBatch();
        var hashTask = batch.HashSetAsync(RedisKeys.LobbyGames(lobbyId), game.GameId.ToString(), json);
        var ttlTask  = batch.KeyExpireAsync(RedisKeys.LobbyGames(lobbyId), ttl);
        batch.Execute();
        await Task.WhenAll(hashTask, ttlTask).ConfigureAwait(false);
    }

    public async Task SetActiveGameAsync(Guid lobbyId, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(activeGame);
        await _db.StringSetAsync(RedisKeys.LobbyActive(lobbyId), json, ttl).ConfigureAwait(false);
    }

    // KEYS[1] = games hash, KEYS[2] = active game key
    // ARGV[1] = gameId, ARGV[2] = game JSON, ARGV[3] = active game JSON, ARGV[4] = TTL seconds
    private static readonly string AddAndSetActiveScript = @"
redis.call('HSET', KEYS[1], ARGV[1], ARGV[2])
redis.call('SET', KEYS[2], ARGV[3], 'EX', tonumber(ARGV[4]))
redis.call('EXPIRE', KEYS[1], tonumber(ARGV[4]))
return 1
";

    public async Task AddAndSetActiveGameAsync(Guid lobbyId, LobbyGameInfo game, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var gameJson = JsonSerializer.Serialize(game);
        var activeJson = JsonSerializer.Serialize(activeGame);
        var ttlSeconds = (long)Math.Ceiling(ttl.TotalSeconds);

        await _db.ScriptEvaluateAsync(
            AddAndSetActiveScript,
            new RedisKey[] { RedisKeys.LobbyGames(lobbyId), RedisKeys.LobbyActive(lobbyId) },
            new RedisValue[] { game.GameId.ToString(), gameJson, activeJson, ttlSeconds }).ConfigureAwait(false);
        _logger.LogDebug("Game {GameId} ({GameType}) set as active for lobby {LobbyId}", game.GameId, game.GameType, lobbyId);
    }

    public async Task<LobbyGamesSnapshot> GetSnapshotAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var batch      = _db.CreateBatch();
        var gamesTask  = batch.HashGetAllAsync(RedisKeys.LobbyGames(lobbyId));
        var activeTask = batch.StringGetAsync(RedisKeys.LobbyActive(lobbyId));
        batch.Execute();
        await Task.WhenAll(gamesTask, activeTask).ConfigureAwait(false);
        var gamesEntries = await gamesTask.ConfigureAwait(false);
        var activeRaw    = await activeTask.ConfigureAwait(false);

        var games = new List<LobbyGameInfo>(gamesEntries.Length);
        foreach (var entry in gamesEntries)
        {
            if (entry.Value.IsNullOrEmpty) continue;
            try
            {
                var game = JsonSerializer.Deserialize<LobbyGameInfo>((string)entry.Value!);
                if (game is not null) games.Add(game);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex,
                    "Data loss: failed to deserialize LobbyGameInfo entry for lobby {LobbyId} — entry skipped. " +
                    "Raw key: {RawKey}. Check Redis for corrupt data.",
                    lobbyId, entry.Name);
            }
        }

        ActiveLobbyGame? active = null;
        if (!activeRaw.IsNullOrEmpty)
        {
            try
            {
                active = JsonSerializer.Deserialize<ActiveLobbyGame>((string)activeRaw!);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize ActiveLobbyGame for lobby {LobbyId}", lobbyId);
            }
        }

        // Sort by StartedAt to preserve insertion order (Hash has no guaranteed order).
        games.Sort((a, b) => a.StartedAt.CompareTo(b.StartedAt));
        return new LobbyGamesSnapshot(lobbyId, active, games);
    }

    public async Task UpdateGameStatusAsync(Guid lobbyId, Guid gameId, SyncroGameStatus status, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var keys = new RedisKey[]  { RedisKeys.LobbyActive(lobbyId), RedisKeys.LobbyGames(lobbyId) };
        var args = new RedisValue[] { gameId.ToString(), (string)status };
        await _db.ScriptEvaluateAsync(UpdateGameStatusScript, keys, args).ConfigureAwait(false);
        _logger.LogDebug("Game {GameId} status updated to {Status} in lobby {LobbyId}", gameId, status, lobbyId);
    }

    public async Task ClearActiveGameAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        await _db.KeyDeleteAsync(RedisKeys.LobbyActive(lobbyId)).ConfigureAwait(false);
        _logger.LogDebug("Active game cleared for lobby {LobbyId}", lobbyId);
    }
}
