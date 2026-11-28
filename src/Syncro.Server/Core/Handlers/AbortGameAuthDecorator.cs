using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server.Abstractions.Authorization;
using static Syncro.Server.Abstractions.Authorization.TokenLobbyValidator;

namespace Syncro.Server.Core.Handlers;

/// <summary>
/// Validates token lobby ownership and host role before delegating to <see cref="IAbortGameHandler"/>.
/// </summary>
internal sealed class AbortGameAuthDecorator : IAbortGameHandler
{
    private readonly IAbortGameHandler _inner;
    private readonly IGameAuthorizationService _authService;
    private readonly ILogger<AbortGameAuthDecorator> _logger;

    public AbortGameAuthDecorator(
        IAbortGameHandler inner,
        IGameAuthorizationService authService,
        ILogger<AbortGameAuthDecorator> logger)
    {
        _inner = inner;
        _authService = authService;
        _logger = logger;
    }

    public async Task<CommandResult> HandleAsync(Guid lobbyId, Guid gameId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!IsValid(tokenLobbyId, lobbyId))
        {
            _logger.LogWarning("AbortGame unauthorized: player {PlayerId} token lobby mismatch for lobby {LobbyId}", callerId, lobbyId);
            return UnauthorizedResult();
        }

        if (!await _authService.IsHostAsync(lobbyId, callerId, ct).ConfigureAwait(false))
            return new CommandResult(false, SyncroReasonCode.Unauthorized, "Only host can abort game");

        return await _inner.HandleAsync(lobbyId, gameId, callerId, tokenLobbyId, ct).ConfigureAwait(false);
    }
}
