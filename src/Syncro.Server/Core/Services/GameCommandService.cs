using Syncro.Contracts;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Handlers;

namespace Syncro.Server.Core.Services;

/// <summary>
/// Thin facade that composes the three auth-decorated game handlers.
/// All authorization and validation logic lives in the decorators;
/// all game logic lives in the handlers.
/// </summary>
internal sealed class GameCommandService : IGameCommandService
{
    private readonly IStartGameHandler _startGame;
    private readonly ISendActionHandler _sendAction;
    private readonly IAbortGameHandler _abortGame;

    public GameCommandService(
        IStartGameHandler startGame,
        ISendActionHandler sendAction,
        IAbortGameHandler abortGame)
    {
        _startGame = startGame;
        _sendAction = sendAction;
        _abortGame = abortGame;
    }

    public Task<CommandResult> StartGameAsync(StartGameRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default) =>
        _startGame.HandleAsync(request, callerId, tokenLobbyId, ct);

    public Task<ActionAck> SendActionAsync(SendActionRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default) =>
        _sendAction.HandleAsync(request, callerId, tokenLobbyId, ct);

    public Task<CommandResult> AbortGameAsync(Guid lobbyId, Guid gameId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default) =>
        _abortGame.HandleAsync(lobbyId, gameId, callerId, tokenLobbyId, ct);
}
