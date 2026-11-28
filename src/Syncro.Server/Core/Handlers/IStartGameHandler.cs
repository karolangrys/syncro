using Syncro.Contracts;

namespace Syncro.Server.Core.Handlers;

internal interface IStartGameHandler
{
    Task<CommandResult> HandleAsync(StartGameRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
