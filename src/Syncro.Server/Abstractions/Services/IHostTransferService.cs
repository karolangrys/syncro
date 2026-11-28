using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface IHostTransferService
{
    Task<CommandResult> TransferOwnershipAsync(Guid lobbyId, string callerId, string targetPlayerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
