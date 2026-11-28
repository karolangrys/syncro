using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface ILobbyPlayerManagementService
{
    Task<CommandResult> ToggleReadyAsync(Guid lobbyId, string playerId, bool isReady, Guid? tokenLobbyId = null, CancellationToken ct = default);
    Task<CommandResult> KickPlayerAsync(Guid lobbyId, string targetPlayerId, string callerId, Guid? tokenLobbyId = null, CancellationToken ct = default);
}
