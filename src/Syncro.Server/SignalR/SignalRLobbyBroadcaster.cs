using Microsoft.AspNetCore.SignalR;
using Syncro.Contracts;
using Syncro.Server;
using Syncro.Server.Abstractions.Broadcasting;

namespace Syncro.AspNetCore.SignalR;

internal sealed class SignalRLobbyBroadcaster : ILobbyBroadcaster
{
    private readonly IHubContext<SyncroHub> _hub;

    public SignalRLobbyBroadcaster(IHubContext<SyncroHub> hub) => _hub = hub;

    public Task BroadcastLobbyPlayersUpdatedAsync(Guid lobbyId, LobbyPlayersUpdated msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.LobbyPlayersUpdated, msg, ct);

    public Task BroadcastPlayerLeftAsync(Guid lobbyId, PlayerLeft msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.PlayerLeft, msg, ct);

    public Task BroadcastLobbyGamesAsync(Guid lobbyId, LobbyGamesUpdated msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.LobbyGamesUpdated, msg, ct);

    public Task BroadcastGameAbortedAsync(Guid lobbyId, GameAborted msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.GameAborted, msg, ct);

    public Task BroadcastGameFinishedAsync(Guid lobbyId, GameFinished msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.GameFinished, msg, ct);

    public Task SendPlayerKickedAsync(string playerId, PlayerKicked msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Player(playerId)).SendAsync(SyncroEvents.PlayerKicked, msg, ct);
}
