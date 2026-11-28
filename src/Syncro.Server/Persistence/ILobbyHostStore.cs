namespace Syncro.Persistence.Abstractions;

/// <summary>
/// Manages the host (owner) field of a lobby.
/// Inject this interface when a service only needs host lookup or transfer —
/// prefer it over <see cref="ILobbyDirectory"/> to satisfy ISP.
/// </summary>
public interface ILobbyHostStore
{
    Task<string?> GetHostAsync(Guid lobbyId, CancellationToken ct = default);
    Task SetHostAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
}
