using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Broadcasting;

/// <summary>
/// Broadcasts game-state events: public state updates and player-specific private state.
/// Inject this interface when a service only deals with game state (not lobby lifecycle events).
/// </summary>
public interface IGameStateBroadcaster
{
    Task BroadcastPublicStateAsync(Guid lobbyId, PublicStateUpdated msg, CancellationToken ct = default);
    Task BroadcastGameEventsAsync(Guid lobbyId, GameEventsEmitted msg, CancellationToken ct = default);
    Task SendPrivateStateToPlayerAsync(string playerId, PrivateStateUpdated msg, CancellationToken ct = default);
    Task SendPublicStatePendingToPlayerAsync(string playerId, PublicStatePending msg, CancellationToken ct = default);
    Task SendGameInProgressToPlayerAsync(string playerId, GameInProgress msg, CancellationToken ct = default);
    Task SendLobbyGamesUpdatedToPlayerAsync(string playerId, LobbyGamesUpdated msg, CancellationToken ct = default);
}
