namespace Syncro.Persistence.Abstractions;

/// <summary>
/// Tracks live game-server shards via periodic heartbeats so the Directory service can
/// route new lobbies to healthy shards and fail over lobbies away from dead shards.
/// </summary>
public interface IShardHealthRegistry
{
    Task ReportHeartbeatAsync(string shardId, TimeSpan ttl, CancellationToken ct = default);
    Task RemoveHeartbeatAsync(string shardId, CancellationToken ct = default);
    Task<bool> IsShardHealthyAsync(string shardId, CancellationToken ct = default);
    Task<IReadOnlySet<string>> GetHealthyShardsAsync(IEnumerable<string> candidateShardIds, CancellationToken ct = default);
}
