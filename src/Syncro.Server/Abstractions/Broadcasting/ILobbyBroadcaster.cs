using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Broadcasting;

/// <summary>
/// Broadcasts lobby lifecycle events (player changes, game list changes, abort/finish signals).
/// For game-state updates use <see cref="IGameStateBroadcaster"/>.
/// </summary>
public interface ILobbyBroadcaster
{
    Task BroadcastLobbyPlayersUpdatedAsync(Guid lobbyId, LobbyPlayersUpdated msg, CancellationToken ct = default);
    Task BroadcastPlayerLeftAsync(Guid lobbyId, PlayerLeft msg, CancellationToken ct = default);
    Task BroadcastLobbyGamesAsync(Guid lobbyId, LobbyGamesUpdated msg, CancellationToken ct = default);
    Task BroadcastGameAbortedAsync(Guid lobbyId, GameAborted msg, CancellationToken ct = default);
    Task BroadcastGameFinishedAsync(Guid lobbyId, GameFinished msg, CancellationToken ct = default);
    Task SendPlayerKickedAsync(string playerId, PlayerKicked msg, CancellationToken ct = default);
}
