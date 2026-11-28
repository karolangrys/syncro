using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Services;

public interface IGameFinalizationService
{
    Task FinalizeAsync(
        Guid lobbyId,
        Guid gameId,
        SyncroGameStatus finalStatus,
        CancellationToken ct = default,
        bool broadcastLobbyUpdates = true);

    Task BroadcastPostGameLobbyStateAsync(Guid lobbyId, CancellationToken ct = default);
}
