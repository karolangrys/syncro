using Syncro.Contracts;

namespace Syncro.Runtime.Abstractions;

public interface IGameConfig
{
    string GameType { get; }
    int MinPlayers { get; }
    int MaxPlayers { get; }
    bool SpectatingAllowed { get; }
}

public interface IGameLifecycle : IGameConfig
{
    /// <summary>
    /// Creates the initial game state. Receives all players currently in the lobby so the game can
    /// initialize turn order, hands, scores, and player display names immediately at start.
    /// </summary>
    Task<GameState> CreateInitialStateAsync(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        string? config = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a player action to the current state.
    /// The returned <see cref="ActionResult.Accepted.NewState"/> must have a <see cref="GameState.Revision"/>
    /// strictly greater than <paramref name="current"/>'s revision.
    /// </summary>
    Task<ActionResult> ApplyActionAsync(
        GameState current,
        string actionType,
        string? payload,
        string playerId,
        CancellationToken cancellationToken = default);
}
