using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Abstractions.Services;

namespace Syncro.Server.Core.Services;

internal sealed class LobbyPlayerManagementService : ILobbyPlayerManagementService
{
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly ILobbyBanStore _banStore;
    private readonly ILobbyHostStore _hostStore;
    private readonly IActionRateLimiter _rateLimiter;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly IDistributedGameExecutor _executor;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<LobbyPlayerManagementService> _logger;

    public LobbyPlayerManagementService(
        ILobbyPlayerDirectory playerDirectory,
        ILobbyBanStore banStore,
        ILobbyHostStore hostStore,
        IActionRateLimiter rateLimiter,
        ILobbyBroadcaster lobbyBroadcaster,
        IDistributedGameExecutor executor,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<LobbyPlayerManagementService> logger)
    {
        _playerDirectory = playerDirectory;
        _banStore = banStore;
        _hostStore = hostStore;
        _rateLimiter = rateLimiter;
        _lobbyBroadcaster = lobbyBroadcaster;
        _executor = executor;
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<CommandResult> ToggleReadyAsync(
        Guid lobbyId,
        string playerId,
        bool isReady,
        Guid? tokenLobbyId = null,
        CancellationToken ct = default)
    {
        if (tokenLobbyId.HasValue && !TokenLobbyValidator.IsValid(tokenLobbyId, lobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        IReadOnlyList<LobbyPlayer>? updatedPlayers = null;

        var result = await _executor.ExecuteAsync(
            lobbyId,
            operation: async innerCt =>
            {
                var player = await _playerDirectory.GetPlayerAsync(lobbyId, playerId, innerCt).ConfigureAwait(false);
                if (player is null)
                    return new CommandResult(false, SyncroReasonCode.NotFound, "Player not found in lobby");

                if (player.IsReady == isReady)
                    return new CommandResult(true, SyncroReasonCode.Ok);

                await _playerDirectory.UpdatePlayerReadyAsync(lobbyId, playerId, isReady, innerCt).ConfigureAwait(false);
                updatedPlayers = await _playerDirectory.GetPlayersAsync(lobbyId, innerCt).ConfigureAwait(false);
                return new CommandResult(true, SyncroReasonCode.Ok);
            },
            onNotOwner: _ => Task.FromResult(new CommandResult(false, SyncroReasonCode.NotOwner, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs)),
            onLockTimeout: _ =>
            {
                _logger.LogWarning("ToggleReadyAsync: failed to acquire lock for lobby {LobbyId}", lobbyId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            ct: ct).ConfigureAwait(false);

        if (result.Success && updatedPlayers is not null)
        {
            await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(
                lobbyId,
                new LobbyPlayersUpdated(lobbyId, updatedPlayers),
                ct).ConfigureAwait(false);
        }

        return result;
    }

    public async Task<CommandResult> KickPlayerAsync(
        Guid lobbyId,
        string targetPlayerId,
        string callerId,
        Guid? tokenLobbyId = null,
        CancellationToken ct = default)
    {
        if (tokenLobbyId.HasValue && !TokenLobbyValidator.IsValid(tokenLobbyId, lobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        if (targetPlayerId == callerId)
            return new CommandResult(false, SyncroReasonCode.InvalidRequest, "Cannot kick yourself");

        IReadOnlyList<LobbyPlayer>? remainingPlayers = null;

        var result = await _executor.ExecuteAsync(
            lobbyId,
            operation: async innerCt =>
            {
                var hostId = await _hostStore.GetHostAsync(lobbyId, innerCt).ConfigureAwait(false);
                if (hostId != callerId)
                {
                    _logger.LogWarning("KickPlayerAsync: non-host {CallerId} tried to kick {TargetId} from {LobbyId}", callerId, targetPlayerId, lobbyId);
                    return new CommandResult(false, SyncroReasonCode.Unauthorized, "Only the host can kick players");
                }

                var targetPlayer = await _playerDirectory.GetPlayerAsync(lobbyId, targetPlayerId, innerCt).ConfigureAwait(false);
                if (targetPlayer is null)
                    return new CommandResult(false, SyncroReasonCode.NotFound, "Target player not found in lobby");

                await _banStore.BanPlayerAsync(lobbyId, targetPlayerId, _optionsMonitor.CurrentValue.LobbyTtl, innerCt).ConfigureAwait(false);
                await _playerDirectory.RemovePlayerAsync(lobbyId, targetPlayerId, innerCt).ConfigureAwait(false);
                remainingPlayers = await _playerDirectory.GetPlayersAsync(lobbyId, innerCt).ConfigureAwait(false);

                return new CommandResult(true, SyncroReasonCode.Ok, "Player kicked");
            },
            onNotOwner: _ => Task.FromResult(new CommandResult(false, SyncroReasonCode.NotOwner, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs)),
            onLockTimeout: _ =>
            {
                _logger.LogWarning("KickPlayerAsync: failed to acquire lock for lobby {LobbyId}", lobbyId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            ct: ct).ConfigureAwait(false);

        if (!result.Success)
            return result;

        _rateLimiter.Clear(targetPlayerId);
        await _lobbyBroadcaster.SendPlayerKickedAsync(
            targetPlayerId,
            new PlayerKicked(lobbyId, callerId, targetPlayerId),
            ct).ConfigureAwait(false);
        await _lobbyBroadcaster.BroadcastPlayerLeftAsync(
            lobbyId,
            new PlayerLeft(lobbyId, targetPlayerId),
            ct).ConfigureAwait(false);

        if (remainingPlayers is { Count: > 0 })
        {
            await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(
                lobbyId,
                new LobbyPlayersUpdated(lobbyId, remainingPlayers),
                ct).ConfigureAwait(false);
        }

        return result;
    }
}
