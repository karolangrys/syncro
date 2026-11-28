using Syncro.Contracts;

namespace Syncro.Persistence.Abstractions;

public interface ILobbyPlayerDirectory
{
    Task AddPlayerAsync(Guid lobbyId, LobbyPlayer player, TimeSpan ttl, CancellationToken ct = default);
    Task<LobbyPlayer?> GetPlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
    Task RemovePlayerAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
    Task UpdatePlayerRoleAsync(Guid lobbyId, string playerId, LobbyPlayerRole role, CancellationToken ct = default);
    Task UpdatePlayerHostAsync(Guid lobbyId, string playerId, bool isHost, CancellationToken ct = default);
    Task UpdatePlayerReadyAsync(Guid lobbyId, string playerId, bool isReady, CancellationToken ct = default);
    Task ResetAllRolesToPlayingAsync(Guid lobbyId, CancellationToken ct = default);
    Task<IReadOnlyList<LobbyPlayer>> GetPlayersAsync(Guid lobbyId, CancellationToken ct = default);
}
