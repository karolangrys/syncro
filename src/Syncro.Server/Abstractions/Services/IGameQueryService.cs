using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface IGameQueryService
{
    Task<CommandResult> GetLobbyGamesSnapshotAsync(Guid lobbyId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
    Task<CommandResult> RequestFullStateAsync(RequestFullStateRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
    Task<CommandResult> GetGameEventsAsync(GetGameEventsRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
