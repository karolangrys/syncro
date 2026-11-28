using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core.Handlers;

internal sealed class GameCreationValidator
{
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly ILobbyPlayerDirectory _playerDirectory;

    public GameCreationValidator(ILobbyGameDirectory gameDirectory, ILobbyPlayerDirectory playerDirectory)
    {
        _gameDirectory = gameDirectory;
        _playerDirectory = playerDirectory;
    }

    public async Task<(CommandResult? Error, LobbyGamesSnapshot Snapshot, IReadOnlyList<LobbyPlayer> Players)> ValidateAsync(
        Guid lobbyId,
        IGameLifecycle runtime,
        CancellationToken ct)
    {
        var snapshot = await _gameDirectory.GetSnapshotAsync(lobbyId, ct).ConfigureAwait(false);
        if (snapshot.ActiveGame?.IsActive == true)
            return (new CommandResult(false, SyncroReasonCode.Conflict, "Active game already exists"), snapshot, Array.Empty<LobbyPlayer>());

        var players = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
        var playingCount = players.Count(p => p.Role == LobbyPlayerRole.Playing);

        if (playingCount < runtime.MinPlayers)
            return (new CommandResult(false, SyncroReasonCode.InvalidRequest,
                $"Not enough players: need at least {runtime.MinPlayers}, have {playingCount}"), snapshot, players);

        if (playingCount > runtime.MaxPlayers)
            return (new CommandResult(false, SyncroReasonCode.InvalidRequest,
                $"Too many players: maximum is {runtime.MaxPlayers}, have {playingCount}"), snapshot, players);

        return (null, snapshot, players);
    }
}
