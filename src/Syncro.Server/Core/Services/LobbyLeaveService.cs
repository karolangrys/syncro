using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Abstractions.Services;

namespace Syncro.Server.Core.Services;

internal sealed class LobbyLeaveService : ILobbyLeaveService
{
    private readonly ILobbyHostStore _hostStore;
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly IActionRateLimiter _rateLimiter;
    private readonly ILobbyLockProvider _lockProvider;
    private readonly IOwnershipStore _ownershipStore;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<LobbyLeaveService> _logger;

    public LobbyLeaveService(
        ILobbyHostStore hostStore,
        ILobbyPlayerDirectory lobbyPlayerDirectory,
        ILobbyBroadcaster lobbyBroadcaster,
        IActionRateLimiter rateLimiter,
        ILobbyLockProvider lockProvider,
        IOwnershipStore ownershipStore,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<LobbyLeaveService> logger)
    {
        _hostStore = hostStore;
        _playerDirectory = lobbyPlayerDirectory;
        _lobbyBroadcaster = lobbyBroadcaster;
        _rateLimiter = rateLimiter;
        _lockProvider = lockProvider;
        _ownershipStore = ownershipStore;
        _optionsMonitor = options;
        _logger = logger;
    }

    public Task LeaveAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
        => RemoveAndTransferHostIfNeededAsync(lobbyId, playerId, isExplicitLeave: true, ct);

    public Task HandleDisconnectAsync(Guid lobbyId, string playerId, CancellationToken ct = default)
        => RemoveAndTransferHostIfNeededAsync(lobbyId, playerId, isExplicitLeave: false, ct);

    private async Task RemoveAndTransferHostIfNeededAsync(
        Guid lobbyId,
        string playerId,
        bool isExplicitLeave,
        CancellationToken ct)
    {
        var lobbyLock = _lockProvider.GetLock(lobbyId);
        if (!await lobbyLock.WaitAsync(_optionsMonitor.CurrentValue.LobbyLockTimeout, ct).ConfigureAwait(false))
        {
            _logger.LogWarning(
                "{Operation}: failed to acquire lock for lobby {LobbyId}, player {PlayerId} removal is best-effort",
                isExplicitLeave ? "LeaveAsync" : "HandleDisconnectAsync",
                lobbyId,
                playerId);
            return;
        }

        var isEmpty = false;
        IReadOnlyList<LobbyPlayer>? updatedPlayers = null;
        try
        {
            await _playerDirectory.RemovePlayerAsync(lobbyId, playerId, ct).ConfigureAwait(false);
            var players = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);

            if (players.Count == 0)
            {
                isEmpty = true;
            }
            else
            {
                var hostId = await _hostStore.GetHostAsync(lobbyId, ct).ConfigureAwait(false);
                if (hostId == playerId)
                {
                    await TransferHostToNextPlayerAsync(lobbyId, playerId, players, ct).ConfigureAwait(false);
                    updatedPlayers = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
                }
                else
                {
                    updatedPlayers = players;
                }
            }
        }
        finally
        {
            lobbyLock.Release();
        }

        await _lobbyBroadcaster.BroadcastPlayerLeftAsync(lobbyId, new PlayerLeft(lobbyId, playerId), ct).ConfigureAwait(false);
        _rateLimiter.Clear(playerId);

        if (isEmpty)
        {
            await _ownershipStore.ReleaseAsync(lobbyId, _optionsMonitor.CurrentValue.InstanceId, ct).ConfigureAwait(false);
            _lockProvider.Release(lobbyId);
            _logger.LogInformation("Lobby {LobbyId} is empty after {Operation}, cleaned up", lobbyId, isExplicitLeave ? "leave" : "disconnect");
            return;
        }

        if (updatedPlayers is not null)
        {
            await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(
                lobbyId,
                new LobbyPlayersUpdated(lobbyId, updatedPlayers),
                ct).ConfigureAwait(false);
        }
    }

    private async Task TransferHostToNextPlayerAsync(
        Guid lobbyId,
        string departedPlayerId,
        IReadOnlyList<LobbyPlayer> remainingPlayers,
        CancellationToken ct)
    {
        var next = remainingPlayers.FirstOrDefault(p => p.PlayerId != departedPlayerId);
        if (next is null) return;

        await _hostStore.SetHostAsync(lobbyId, next.PlayerId, ct).ConfigureAwait(false);
        await _playerDirectory.UpdatePlayerHostAsync(lobbyId, next.PlayerId, true, ct).ConfigureAwait(false);
        _logger.LogInformation("Host auto-transferred to {NewHost} in lobby {LobbyId}", next.PlayerId, lobbyId);
    }
}
