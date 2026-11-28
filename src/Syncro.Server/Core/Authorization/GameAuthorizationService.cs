using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions.Authorization;

namespace Syncro.Server.Core.Authorization;

internal sealed class GameAuthorizationService : IGameAuthorizationService
{
    private readonly ILobbyHostStore _hostStore;
    private readonly ILobbyPlayerDirectory _playerDirectory;

    public GameAuthorizationService(
        ILobbyHostStore hostStore,
        ILobbyPlayerDirectory playerDirectory)
    {
        _hostStore = hostStore;
        _playerDirectory = playerDirectory;
    }

    public async Task<bool> IsHostAsync(Guid lobbyId, string callerId, CancellationToken ct = default)
    {
        var hostId = await _hostStore.GetHostAsync(lobbyId, ct).ConfigureAwait(false);
        return hostId == callerId;
    }

    public async Task<bool> IsInLobbyAsync(Guid lobbyId, string callerId, CancellationToken ct = default)
    {
        var player = await _playerDirectory.GetPlayerAsync(lobbyId, callerId, ct).ConfigureAwait(false);
        return player is not null;
    }

    public async Task<LobbyPlayer?> GetPlayingPlayerAsync(Guid lobbyId, string callerId, CancellationToken ct = default)
    {
        var player = await _playerDirectory.GetPlayerAsync(lobbyId, callerId, ct).ConfigureAwait(false);
        return player?.Role == LobbyPlayerRole.Playing ? player : null;
    }
}
