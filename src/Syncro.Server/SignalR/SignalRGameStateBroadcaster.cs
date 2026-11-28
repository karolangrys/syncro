using Microsoft.AspNetCore.SignalR;
using Syncro.Contracts;
using Syncro.Server;
using Syncro.Server.Abstractions.Broadcasting;

namespace Syncro.AspNetCore.SignalR;

internal sealed class SignalRGameStateBroadcaster : IGameStateBroadcaster
{
    private readonly IHubContext<SyncroHub> _hub;

    public SignalRGameStateBroadcaster(IHubContext<SyncroHub> hub) => _hub = hub;

    public Task BroadcastPublicStateAsync(Guid lobbyId, PublicStateUpdated msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.PublicStateUpdated, msg, ct);

    public Task BroadcastGameEventsAsync(Guid lobbyId, GameEventsEmitted msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Lobby(lobbyId)).SendAsync(SyncroEvents.GameEventsEmitted, msg, ct);

    public Task SendPrivateStateToPlayerAsync(string playerId, PrivateStateUpdated msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Player(playerId)).SendAsync(SyncroEvents.PrivateStateUpdated, msg, ct);

    public Task SendPublicStatePendingToPlayerAsync(string playerId, PublicStatePending msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Player(playerId)).SendAsync(SyncroEvents.PublicStatePending, msg, ct);

    public Task SendGameInProgressToPlayerAsync(string playerId, GameInProgress msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Player(playerId)).SendAsync(SyncroEvents.GameInProgress, msg, ct);

    public Task SendLobbyGamesUpdatedToPlayerAsync(string playerId, LobbyGamesUpdated msg, CancellationToken ct = default) =>
        _hub.Clients.Group(SyncroGroups.Player(playerId)).SendAsync(SyncroEvents.LobbyGamesUpdated, msg, ct);
}
