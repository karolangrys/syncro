using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface IGameCommandService
{
    Task<CommandResult> StartGameAsync(StartGameRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
    Task<CommandResult> AbortGameAsync(Guid lobbyId, Guid gameId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
    Task<ActionAck> SendActionAsync(SendActionRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
