using Syncro.Runtime.Abstractions;

namespace Syncro.Persistence.Abstractions;

public interface IGameStateStore
{
    /// <returns><c>true</c> if saved; <c>false</c> if a CAS conflict was detected (stale revision).</returns>
    Task<bool> SaveAsync(GameState state, TimeSpan? ttl = null, CancellationToken ct = default);
    Task<GameState?> LoadAsync(Guid gameId, CancellationToken ct = default);
    Task DeleteAsync(Guid gameId, CancellationToken ct = default);
    /// <summary>Updates the TTL of an existing game state entry without modifying its contents.</summary>
    Task SetTtlAsync(Guid gameId, TimeSpan ttl, CancellationToken ct = default);
}
