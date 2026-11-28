using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using static Syncro.Server.Abstractions.Authorization.TokenLobbyValidator;

namespace Syncro.Server.Core.Handlers;

/// <summary>
/// Validates token lobby ownership, playing role, payload size, and rate limit
/// before delegating to <see cref="ISendActionHandler"/>.
/// </summary>
internal sealed class SendActionAuthDecorator : ISendActionHandler
{
    private readonly ISendActionHandler _inner;
    private readonly IGameAuthorizationService _authService;
    private readonly IActionRateLimiter _rateLimiter;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<SendActionAuthDecorator> _logger;

    public SendActionAuthDecorator(
        ISendActionHandler inner,
        IGameAuthorizationService authService,
        IActionRateLimiter rateLimiter,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<SendActionAuthDecorator> logger)
    {
        _inner = inner;
        _authService = authService;
        _rateLimiter = rateLimiter;
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<ActionAck> HandleAsync(SendActionRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!IsValid(tokenLobbyId, request.LobbyId))
        {
            _logger.LogWarning("SendAction unauthorized: player {PlayerId} token lobby mismatch for lobby {LobbyId}", callerId, request.LobbyId);
            return UnauthorizedAck();
        }

        if (request.Payload is not null && System.Text.Encoding.UTF8.GetByteCount(request.Payload) > _optionsMonitor.CurrentValue.MaxActionPayloadBytes)
        {
            _logger.LogWarning("SendAction payload too large from player {PlayerId} in lobby {LobbyId}", callerId, request.LobbyId);
            return new ActionAck(false, SyncroReasonCode.InvalidRequest, Revision: -1);
        }

        // Check player role before rate limiting — spectators are rejected without consuming rate limit budget
        var caller = await _authService.GetPlayingPlayerAsync(request.LobbyId, callerId, ct).ConfigureAwait(false);
        if (caller is null)
            return new ActionAck(false, SyncroReasonCode.InvalidRequest, Revision: -1);

        if (!_rateLimiter.IsAllowed(callerId, out var retryAfterMs))
            return new ActionAck(false, SyncroReasonCode.RateLimited, Revision: -1, RetryAfterMs: retryAfterMs);

        return await _inner.HandleAsync(request, callerId, tokenLobbyId, ct).ConfigureAwait(false);
    }
}
