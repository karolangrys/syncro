namespace Syncro.Persistence.Abstractions;

public interface IOwnershipStore
{
    /// <summary>Tries to acquire ownership of a lobby for this instance. Returns true if acquired or already owned by this instance.</summary>
    Task<bool> TryAcquireAsync(Guid lobbyId, string instanceId, TimeSpan ttl, CancellationToken ct = default);
    Task<string?> GetOwnerAsync(Guid lobbyId, CancellationToken ct = default);
    Task<bool> IsOwnerAsync(Guid lobbyId, string instanceId, CancellationToken ct = default);
    /// <summary>Releases ownership of a lobby if currently owned by this instance. No-op if ownership belongs to another instance.</summary>
    Task ReleaseAsync(Guid lobbyId, string instanceId, CancellationToken ct = default);
}
