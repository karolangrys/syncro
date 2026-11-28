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

internal sealed class HostTransferService : IHostTransferService
{
    private readonly ILobbyHostStore _hostStore;
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly ILobbyLockProvider _lockProvider;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<HostTransferService> _logger;

    public HostTransferService(
        ILobbyHostStore hostStore,
        ILobbyPlayerDirectory lobbyPlayerDirectory,
        ILobbyBroadcaster lobbyBroadcaster,
        ILobbyLockProvider lockProvider,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<HostTransferService> logger)
    {
        _hostStore = hostStore;
        _playerDirectory = lobbyPlayerDirectory;
        _lobbyBroadcaster = lobbyBroadcaster;
        _lockProvider = lockProvider;
        _optionsMonitor = options;
        _logger = logger;
    }

    // Direct locking via ILobbyLockProvider (without IDistributedGameExecutor) is intentional here.
    // This method is invoked exclusively from the SignalR hub. An active hub connection guarantees
    // that this instance already owns the lobby (ownership was acquired when the player joined, and
    // the TTL is continuously renewed by game actions). Using IDistributedGameExecutor would add an
    // unnecessary Redis round-trip on every host transfer.
    public async Task<CommandResult> TransferOwnershipAsync(Guid lobbyId, string callerId, string targetPlayerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!TokenLobbyValidator.IsValid(tokenLobbyId, lobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        var lobbyLock = _lockProvider.GetLock(lobbyId);
        if (!await lobbyLock.WaitAsync(_optionsMonitor.CurrentValue.LobbyLockTimeout, ct).ConfigureAwait(false))
        {
            _logger.LogWarning("TransferOwnership: failed to acquire lock for lobby {LobbyId}", lobbyId);
            return new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs);
        }

        IReadOnlyList<LobbyPlayer> updatedPlayers;
        try
        {
            var hostId = await _hostStore.GetHostAsync(lobbyId, ct).ConfigureAwait(false);
            if (hostId != callerId)
                return new CommandResult(false, SyncroReasonCode.Unauthorized, "Only host can transfer ownership");

            var players = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
            if (players.All(p => p.PlayerId != targetPlayerId))
                return new CommandResult(false, SyncroReasonCode.NotFound, "Target player not in lobby");

            await _hostStore.SetHostAsync(lobbyId, targetPlayerId, ct).ConfigureAwait(false);
            await _playerDirectory.UpdatePlayerHostAsync(lobbyId, callerId, false, ct).ConfigureAwait(false);
            await _playerDirectory.UpdatePlayerHostAsync(lobbyId, targetPlayerId, true, ct).ConfigureAwait(false);

            updatedPlayers = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
        }
        finally
        {
            lobbyLock.Release();
        }

        // Broadcast outside the lock to avoid holding it during I/O.
        await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(lobbyId, new LobbyPlayersUpdated(lobbyId, updatedPlayers)).ConfigureAwait(false);
        _logger.LogInformation("Host transferred from {OldHost} to {NewHost} in lobby {LobbyId}", callerId, targetPlayerId, lobbyId);
        return new CommandResult(true, SyncroReasonCode.Ok, "Ownership transferred");
    }
}
