using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Services;

namespace Syncro.Server.Core.Services;

internal sealed class GameFinalizationService : IGameFinalizationService
{
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly IGameStateStore _stateStore;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly ITtlRefreshTracker _ttlRefreshTracker;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<GameFinalizationService> _logger;

    public GameFinalizationService(
        ILobbyPlayerDirectory playerDirectory,
        ILobbyGameDirectory gameDirectory,
        IGameStateStore stateStore,
        ILobbyBroadcaster lobbyBroadcaster,
        ITtlRefreshTracker ttlRefreshTracker,
        IOptionsMonitor<SyncroOptions> optionsMonitor,
        ILogger<GameFinalizationService> logger)
    {
        _playerDirectory = playerDirectory;
        _gameDirectory = gameDirectory;
        _stateStore = stateStore;
        _lobbyBroadcaster = lobbyBroadcaster;
        _ttlRefreshTracker = ttlRefreshTracker;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    public async Task FinalizeAsync(
        Guid lobbyId,
        Guid gameId,
        SyncroGameStatus finalStatus,
        CancellationToken ct = default,
        bool broadcastLobbyUpdates = true)
    {
        _logger.LogDebug("Finalizing game {GameId} in lobby {LobbyId} with status {FinalStatus}", gameId, lobbyId, finalStatus);
        _ttlRefreshTracker.Clear(lobbyId);

        await _gameDirectory.UpdateGameStatusAsync(lobbyId, gameId, finalStatus, ct).ConfigureAwait(false);
        await _gameDirectory.ClearActiveGameAsync(lobbyId, ct).ConfigureAwait(false);
        await _stateStore.SetTtlAsync(gameId, _optionsMonitor.CurrentValue.LobbyTtl, ct).ConfigureAwait(false);
        await _playerDirectory.ResetAllRolesToPlayingAsync(lobbyId, ct).ConfigureAwait(false);

        if (broadcastLobbyUpdates)
        {
            await BroadcastPostGameLobbyStateAsync(lobbyId, ct).ConfigureAwait(false);
        }

        _logger.LogDebug("Game {GameId} finalized in lobby {LobbyId}", gameId, lobbyId);
    }

    public async Task BroadcastPostGameLobbyStateAsync(Guid lobbyId, CancellationToken ct = default)
    {
        var updatedPlayers = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
        await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(
            lobbyId,
            new LobbyPlayersUpdated(lobbyId, updatedPlayers),
            ct).ConfigureAwait(false);

        var gamesSnapshot = await _gameDirectory.GetSnapshotAsync(lobbyId, ct).ConfigureAwait(false);
        await _lobbyBroadcaster.BroadcastLobbyGamesAsync(
            lobbyId,
            new LobbyGamesUpdated(gamesSnapshot),
            ct).ConfigureAwait(false);
    }
}
