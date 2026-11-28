using Syncro.Contracts;

namespace Syncro.Server.Core.Services;

internal interface IGameCompletionOrchestrator
{
    Task CompleteAsync(
        Guid lobbyId,
        Guid gameId,
        SyncroGameStatus finalStatus,
        string? abortedByPlayerId,
        CancellationToken ct,
        bool broadcastLobbyUpdates = true);
}
