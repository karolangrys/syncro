using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;

namespace Syncro.Persistence.Redis.Stores;

internal sealed class RedisLobbyBanStore : ILobbyBanStore
{
    private readonly IDatabase _db;
    private readonly ILogger<RedisLobbyBanStore> _logger;

    public RedisLobbyBanStore(IConnectionMultiplexer redis, ILogger<RedisLobbyBanStore> logger)
    {
        _db = redis.GetDatabase();
        _logger = logger;
    }

    public async Task BanPlayerAsync(Guid lobbyId, string playerId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        
        var key = RedisKeys.LobbyBans(lobbyId);
        var batch = _db.CreateBatch();
        var addResult = batch.SetAddAsync(key, playerId);
        var expireResult = batch.KeyExpireAsync(key, ttl);
        batch.Execute();
        await Task.WhenAll(addResult, expireResult).ConfigureAwait(false);

        _logger.LogDebug("Player {PlayerId} was banned from lobby {LobbyId}", playerId, lobbyId);
    }

    public async Task<bool> IsPlayerBannedAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return await _db.SetContainsAsync(RedisKeys.LobbyBans(lobbyId), playerId).ConfigureAwait(false);
    }
}
