using Syncro.Contracts;
using Syncro.Server.Abstractions.Broadcasting;

namespace Syncro.Tests.Helpers;

public class FakeBroadcaster : ILobbyBroadcaster, IGameStateBroadcaster
{
    public List<LobbyPlayersUpdated> LobbyPlayersUpdated { get; } = new();
    public List<PlayerLeft> PlayerLeft { get; } = new();
    public List<PublicStateUpdated> PublicStateUpdated { get; } = new();
    public List<LobbyGamesUpdated> LobbyGames { get; } = new();
    public List<GameAborted> GameAborted { get; } = new();
    public List<GameFinished> GameFinished { get; } = new();
    public List<GameEventsEmitted> GameEventsEmitted { get; } = new();
    public List<(string PlayerId, PrivateStateUpdated Msg)> PrivateStateSent { get; } = new();
    public List<(string PlayerId, PublicStatePending Msg)> PublicStatePendingSent { get; } = new();
    public List<(string PlayerId, GameInProgress Msg)> GameInProgressSent { get; } = new();
    public List<(string PlayerId, LobbyGamesUpdated Msg)> LobbyGamesUpdatedSent { get; } = new();
    public List<(string PlayerId, PlayerKicked Msg)> PlayerKickedSent { get; } = new();

    public Task BroadcastLobbyPlayersUpdatedAsync(Guid lobbyId, LobbyPlayersUpdated msg, CancellationToken ct = default)
    {
        LobbyPlayersUpdated.Add(msg);
        return Task.CompletedTask;
    }

    public Task BroadcastPlayerLeftAsync(Guid lobbyId, PlayerLeft msg, CancellationToken ct = default)
    {
        PlayerLeft.Add(msg);
        return Task.CompletedTask;
    }

    public Task BroadcastLobbyGamesAsync(Guid lobbyId, LobbyGamesUpdated msg, CancellationToken ct = default)
    {
        LobbyGames.Add(msg);
        return Task.CompletedTask;
    }

    public Task BroadcastPublicStateAsync(Guid lobbyId, PublicStateUpdated msg, CancellationToken ct = default)
    {
        PublicStateUpdated.Add(msg);
        return Task.CompletedTask;
    }

    public Task BroadcastGameAbortedAsync(Guid lobbyId, GameAborted msg, CancellationToken ct = default)
    {
        GameAborted.Add(msg);
        return Task.CompletedTask;
    }

    public Task BroadcastGameFinishedAsync(Guid lobbyId, GameFinished msg, CancellationToken ct = default)
    {
        GameFinished.Add(msg);
        return Task.CompletedTask;
    }

    public Task SendPlayerKickedAsync(string playerId, PlayerKicked msg, CancellationToken ct = default)
    {
        PlayerKickedSent.Add((playerId, msg));
        return Task.CompletedTask;
    }

    public Task BroadcastGameEventsAsync(Guid lobbyId, GameEventsEmitted msg, CancellationToken ct = default)
    {
        GameEventsEmitted.Add(msg);
        return Task.CompletedTask;
    }

    public Task SendPrivateStateToPlayerAsync(string playerId, PrivateStateUpdated msg, CancellationToken ct = default)
    {
        PrivateStateSent.Add((playerId, msg));
        return Task.CompletedTask;
    }

    public Task SendPublicStatePendingToPlayerAsync(string playerId, PublicStatePending msg, CancellationToken ct = default)
    {
        PublicStatePendingSent.Add((playerId, msg));
        return Task.CompletedTask;
    }

    public Task SendGameInProgressToPlayerAsync(string playerId, GameInProgress msg, CancellationToken ct = default)
    {
        GameInProgressSent.Add((playerId, msg));
        return Task.CompletedTask;
    }

    public Task SendLobbyGamesUpdatedToPlayerAsync(string playerId, LobbyGamesUpdated msg, CancellationToken ct = default)
    {
        LobbyGamesUpdatedSent.Add((playerId, msg));
        return Task.CompletedTask;
    }
}
