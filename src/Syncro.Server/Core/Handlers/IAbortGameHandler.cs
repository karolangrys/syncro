using Syncro.Contracts;

namespace Syncro.Server.Core.Handlers;

internal interface IAbortGameHandler
{
    Task<CommandResult> HandleAsync(Guid lobbyId, Guid gameId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
