using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server.Abstractions.Authorization;
using static Syncro.Server.Abstractions.Authorization.TokenLobbyValidator;

namespace Syncro.Server.Core.Handlers;

/// <summary>
/// Validates token lobby ownership and host role before delegating to <see cref="IStartGameHandler"/>.
/// </summary>
internal sealed class StartGameAuthDecorator : IStartGameHandler
{
    private readonly IStartGameHandler _inner;
    private readonly IGameAuthorizationService _authService;
    private readonly ILogger<StartGameAuthDecorator> _logger;

    public StartGameAuthDecorator(
        IStartGameHandler inner,
        IGameAuthorizationService authService,
        ILogger<StartGameAuthDecorator> logger)
    {
        _inner = inner;
        _authService = authService;
        _logger = logger;
    }

    public async Task<CommandResult> HandleAsync(StartGameRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!IsValid(tokenLobbyId, request.LobbyId))
        {
            _logger.LogWarning("StartGame unauthorized: player {PlayerId} token lobby mismatch for lobby {LobbyId}", callerId, request.LobbyId);
            return UnauthorizedResult();
        }

        if (!await _authService.IsHostAsync(request.LobbyId, callerId, ct).ConfigureAwait(false))
            return new CommandResult(false, SyncroReasonCode.Unauthorized, "Only host can start game");

        return await _inner.HandleAsync(request, callerId, tokenLobbyId, ct).ConfigureAwait(false);
    }
}
