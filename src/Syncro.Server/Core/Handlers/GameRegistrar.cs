using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;

namespace Syncro.Server.Core.Handlers;

internal sealed class GameRegistrar
{
    private readonly IGameStateStore _gameStateStore;
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly ILobbyDirectory _lobbyDirectory;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<GameRegistrar> _logger;

    public GameRegistrar(
        IGameStateStore gameStateStore,
        ILobbyGameDirectory gameDirectory,
        ILobbyDirectory lobbyDirectory,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<GameRegistrar> logger)
    {
        _gameStateStore = gameStateStore;
        _gameDirectory = gameDirectory;
        _lobbyDirectory = lobbyDirectory;
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<(bool Saved, LobbyGamesSnapshot? BroadcastSnapshot)> RegisterAsync(
        GameState state,
        LobbyGamesSnapshot currentSnapshot,
        IReadOnlyList<LobbyPlayer> players,
        CancellationToken ct)
    {
        var saved = await _gameStateStore.SaveAsync(state, _optionsMonitor.CurrentValue.GameStateTtl, ct).ConfigureAwait(false);
        if (!saved)
        {
            _logger.LogError("CAS conflict saving initial state for game {GameId} in lobby {LobbyId}", state.GameId, state.LobbyId);
            return (false, null);
        }

        var participantIds = players
            .Where(p => p.Role == LobbyPlayerRole.Playing)
            .Select(p => p.PlayerId)
            .ToArray();

        var gameInfo = new LobbyGameInfo(state.GameId, state.GameType, SyncroGameStatus.Running, DateTimeOffset.UtcNow);
        var activeGame = new ActiveLobbyGame(state.GameId, state.GameType, SyncroGameStatus.Running, state.Revision, participantIds);
        var lobbyTtl = _optionsMonitor.CurrentValue.LobbyTtl;
        await _gameDirectory.AddAndSetActiveGameAsync(state.LobbyId, gameInfo, activeGame, lobbyTtl, ct).ConfigureAwait(false);
        await _lobbyDirectory.RefreshTtlAsync(state.LobbyId, lobbyTtl, ct).ConfigureAwait(false);

        var broadcastSnapshot = new LobbyGamesSnapshot(
            state.LobbyId,
            activeGame,
            currentSnapshot.Games.Append(gameInfo).ToList());

        return (true, broadcastSnapshot);
    }
}
