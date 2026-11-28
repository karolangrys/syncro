using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisLobbyPlayerDirectory : ILobbyPlayerDirectory
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisLobbyPlayerDirectory> _logger;

    private static readonly string RoleField = RedisKeys.LuaFields.Role;
    private static readonly string IsHostField = RedisKeys.LuaFields.IsHost;
    private static readonly string IsReadyField = RedisKeys.LuaFields.IsReady;

    // Field names are defined via RedisKeys.LuaFields (bound to nameof() of the corresponding record properties).
    // WARNING: Changing [JsonPropertyName] on these properties is a breaking change for existing Redis data.
    // KEYS[1] = players hash key
    // ARGV[1] = playerId, ARGV[2] = new role name as string (e.g. "Playing")
    private static readonly string UpdatePlayerRoleScript = $@"
local raw = redis.call('HGET', KEYS[1], ARGV[1])
if not raw then return 0 end
local ok, player = pcall(cjson.decode, raw)
if not ok then return 0 end
player.Role = ARGV[2]
redis.call('HSET', KEYS[1], ARGV[1], cjson.encode(player))
return 1
";

    // KEYS[1] = players hash key
    // ARGV[1] = playerId, ARGV[2] = "1" for true, "0" for false
    private static readonly string UpdatePlayerReadyScript = $@"
local raw = redis.call('HGET', KEYS[1], ARGV[1])
if not raw then return 0 end
local ok, player = pcall(cjson.decode, raw)
if not ok then return 0 end
player.{IsReadyField} = ARGV[2] == '1'
redis.call('HSET', KEYS[1], ARGV[1], cjson.encode(player))
return 1
";

    // KEYS[1] = players hash key
    // ARGV[1] = role name to set (e.g. LobbyPlayerRole.Playing.Name) — passed at call site to avoid hard-coding
    private static readonly string ResetAllRolesToPlayingScript = $@"
local fields = redis.call('HKEYS', KEYS[1])
for _, field in ipairs(fields) do
    local raw = redis.call('HGET', KEYS[1], field)
    if raw then
        local ok, player = pcall(cjson.decode, raw)
        if ok then
            player.{RoleField} = ARGV[1]
            player.{IsReadyField} = false
            redis.call('HSET', KEYS[1], field, cjson.encode(player))
        end
    end
end
return #fields
";

    // KEYS[1] = players hash key
    // ARGV[1] = playerId, ARGV[2] = "1" for true, "0" for false
    private static readonly string UpdatePlayerHostScript = $@"
local raw = redis.call('HGET', KEYS[1], ARGV[1])
if not raw then return 0 end
local ok, player = pcall(cjson.decode, raw)
if not ok then return 0 end
player.{IsHostField} = ARGV[2] == '1'
redis.call('HSET', KEYS[1], ARGV[1], cjson.encode(player))
return 1
";

    public RedisLobbyPlayerDirectory(IConnectionMultiplexer redis, ILogger<RedisLobbyPlayerDirectory> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task AddPlayerAsync(Guid lobbyId, LobbyPlayer player, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var json = JsonSerializer.Serialize(player);
        var score = (double)player.JoinedAt.UtcTicks;

        var batch = _db.CreateBatch();
        var hashTask  = batch.HashSetAsync(RedisKeys.LobbyPlayers(lobbyId), player.PlayerId, json);
        var orderTask = batch.SortedSetAddAsync(RedisKeys.LobbyPlayersOrder(lobbyId), player.PlayerId, score);
        var ttl1Task  = batch.KeyExpireAsync(RedisKeys.LobbyPlayers(lobbyId), ttl);
        var ttl2Task  = batch.KeyExpireAsync(RedisKeys.LobbyPlayersOrder(lobbyId), ttl);
        batch.Execute();
        await Task.WhenAll(hashTask, orderTask, ttl1Task, ttl2Task).ConfigureAwait(false);
        _logger.LogDebug("Player {PlayerId} added to lobby {LobbyId}", player.PlayerId, lobbyId);
    }

    public async Task<LobbyPlayer?> GetPlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var raw = await _db.HashGetAsync(RedisKeys.LobbyPlayers(lobbyId), playerId).ConfigureAwait(false);
        if (raw.IsNullOrEmpty) return null;
        try
        {
            return JsonSerializer.Deserialize<LobbyPlayer>((string)raw!);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to deserialize LobbyPlayer {PlayerId} in lobby {LobbyId}", playerId, lobbyId);
            return null;
        }
    }

    public async Task RemovePlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var batch = _db.CreateBatch();
        var hashTask  = batch.HashDeleteAsync(RedisKeys.LobbyPlayers(lobbyId), playerId);
        var orderTask = batch.SortedSetRemoveAsync(RedisKeys.LobbyPlayersOrder(lobbyId), playerId);
        batch.Execute();
        await Task.WhenAll(hashTask, orderTask).ConfigureAwait(false);
        _logger.LogDebug("Player {PlayerId} removed from lobby {LobbyId}", playerId, lobbyId);
    }

    public async Task UpdatePlayerRoleAsync(Guid lobbyId, string playerId, LobbyPlayerRole role, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var keys = new RedisKey[] { RedisKeys.LobbyPlayers(lobbyId) };
        var args = new RedisValue[] { playerId, (string)role };
        var result = (int)await _db.ScriptEvaluateAsync(UpdatePlayerRoleScript, keys, args).ConfigureAwait(false);
        if (result == 0)
            _logger.LogWarning("UpdatePlayerRole: player {PlayerId} not found in lobby {LobbyId}", playerId, lobbyId);
    }

    public async Task ResetAllRolesToPlayingAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var keys = new RedisKey[] { RedisKeys.LobbyPlayers(lobbyId) };
        var args = new RedisValue[] { LobbyPlayerRole.Playing.Name };
        await _db.ScriptEvaluateAsync(ResetAllRolesToPlayingScript, keys, args).ConfigureAwait(false);
        _logger.LogDebug("All player roles reset to Playing for lobby {LobbyId}", lobbyId);
    }

    public async Task UpdatePlayerHostAsync(Guid lobbyId, string playerId, bool isHost, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var keys = new RedisKey[] { RedisKeys.LobbyPlayers(lobbyId) };
        var args = new RedisValue[] { playerId, isHost ? "1" : "0" };
        var result = (int)await _db.ScriptEvaluateAsync(UpdatePlayerHostScript, keys, args).ConfigureAwait(false);
        if (result == 0)
            _logger.LogWarning("UpdatePlayerHost: player {PlayerId} not found in lobby {LobbyId}", playerId, lobbyId);
    }

    public async Task UpdatePlayerReadyAsync(Guid lobbyId, string playerId, bool isReady, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var keys = new RedisKey[] { RedisKeys.LobbyPlayers(lobbyId) };
        var args = new RedisValue[] { playerId, isReady ? "1" : "0" };
        var result = (int)await _db.ScriptEvaluateAsync(UpdatePlayerReadyScript, keys, args).ConfigureAwait(false);
        if (result == 0)
            _logger.LogWarning("UpdatePlayerReady: player {PlayerId} not found in lobby {LobbyId}", playerId, lobbyId);
    }

    public async Task<IReadOnlyList<LobbyPlayer>> GetPlayersAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        // ZRANGE returns playerIds ordered by JoinedAt score (ascending) — no C# sort needed.
        var orderedIds = await _db.SortedSetRangeByRankAsync(RedisKeys.LobbyPlayersOrder(lobbyId)).ConfigureAwait(false);
        if (orderedIds.Length == 0)
            return Array.Empty<LobbyPlayer>();

        var hashKeys = orderedIds.Select(id => (RedisValue)id).ToArray();
        var rawValues = await _db.HashGetAsync(RedisKeys.LobbyPlayers(lobbyId), hashKeys).ConfigureAwait(false);

        var players = new List<LobbyPlayer>(orderedIds.Length);
        for (var i = 0; i < rawValues.Length; i++)
        {
            if (rawValues[i].IsNullOrEmpty) continue;
            try
            {
                var player = JsonSerializer.Deserialize<LobbyPlayer>((string)rawValues[i]!);
                if (player is not null)
                    players.Add(player);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize LobbyPlayer entry in lobby {LobbyId} for player id {PlayerId}",
                    lobbyId, orderedIds[i]);
            }
        }
        return players;
    }
}
