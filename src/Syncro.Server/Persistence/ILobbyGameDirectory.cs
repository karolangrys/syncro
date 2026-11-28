using Syncro.Contracts;

namespace Syncro.Persistence.Abstractions;

public interface ILobbyGameDirectory
{
    Task AddGameAsync(Guid lobbyId, LobbyGameInfo game, TimeSpan ttl, CancellationToken ct = default);
    Task SetActiveGameAsync(Guid lobbyId, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default);
    Task AddAndSetActiveGameAsync(Guid lobbyId, LobbyGameInfo game, ActiveLobbyGame activeGame, TimeSpan ttl, CancellationToken ct = default);
    Task<LobbyGamesSnapshot> GetSnapshotAsync(Guid lobbyId, CancellationToken ct = default);
    Task UpdateGameStatusAsync(Guid lobbyId, Guid gameId, SyncroGameStatus status, CancellationToken ct = default);
    /// <summary>Removes the active-game pointer so the lobby shows no active game after finalization.</summary>
    Task ClearActiveGameAsync(Guid lobbyId, CancellationToken ct = default);
}
