using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Authorization;

public interface IGameAuthorizationService
{
    Task<bool> IsHostAsync(Guid lobbyId, string callerId, CancellationToken ct = default);
    Task<bool> IsInLobbyAsync(Guid lobbyId, string callerId, CancellationToken ct = default);
    Task<LobbyPlayer?> GetPlayingPlayerAsync(Guid lobbyId, string callerId, CancellationToken ct = default);
}
