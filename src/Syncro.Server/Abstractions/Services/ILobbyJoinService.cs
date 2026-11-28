using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface ILobbyJoinService
{
    Task<CommandResult> JoinLobbyAsync(JoinLobbyRequest request, string playerId, string? userName, Guid? tokenLobbyId, CancellationToken ct = default);
}
