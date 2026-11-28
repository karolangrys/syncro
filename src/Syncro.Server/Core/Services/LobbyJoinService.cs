using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Services;

internal sealed class LobbyJoinService : ILobbyJoinService
{
    private readonly ILobbyDirectory _lobbyDirectory;
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly ILobbyHostStore _hostStore;
    private readonly ILobbyBanStore _banStore;
    private readonly LobbyRoleAssigner _roleAssigner;
    private readonly LateJoinerStateSync _lateJoinerSync;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly IDistributedGameExecutor _executor;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<LobbyJoinService> _logger;
    private readonly IGameStateStore? _gameStateStore;
    private readonly IGameRuntimeRegistry? _runtimeRegistry;
    private readonly IGameTimerExecutor? _timerExecutor;

    public LobbyJoinService(
        ILobbyDirectory lobbyDirectory,
        ILobbyPlayerDirectory playerDirectory,
        ILobbyGameDirectory gameDirectory,
        ILobbyHostStore hostStore,
        ILobbyBanStore banStore,
        LobbyRoleAssigner roleAssigner,
        LateJoinerStateSync lateJoinerSync,
        ILobbyBroadcaster lobbyBroadcaster,
        IDistributedGameExecutor executor,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<LobbyJoinService> logger,
        IGameStateStore? gameStateStore = null,
        IGameRuntimeRegistry? runtimeRegistry = null,
        IGameTimerExecutor? timerExecutor = null)
    {
        _lobbyDirectory = lobbyDirectory;
        _playerDirectory = playerDirectory;
        _gameDirectory = gameDirectory;
        _hostStore = hostStore;
        _banStore = banStore;
        _roleAssigner = roleAssigner;
        _lateJoinerSync = lateJoinerSync;
        _lobbyBroadcaster = lobbyBroadcaster;
        _executor = executor;
        _optionsMonitor = options;
        _logger = logger;
        _gameStateStore = gameStateStore;
        _runtimeRegistry = runtimeRegistry;
        _timerExecutor = timerExecutor;
    }

    public Task<CommandResult> JoinLobbyAsync(JoinLobbyRequest request, string playerId, string? userName, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!TokenLobbyValidator.IsValid(tokenLobbyId, request.LobbyId))
        {
            _logger.LogWarning("JoinLobby unauthorized: player {PlayerId} token lobby mismatch for lobby {LobbyId}", playerId, request.LobbyId);
            return Task.FromResult(TokenLobbyValidator.UnauthorizedResult());
        }

        return _executor.ExecuteAsync(
            request.LobbyId,
            operation: innerCt => ExecuteJoinAsync(request, playerId, userName, innerCt),
            onNotOwner: _ =>
            {
                _logger.LogWarning("JoinLobby: could not acquire ownership for lobby {LobbyId} — another instance may own it", request.LobbyId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.NotOwner, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            onLockTimeout: _ =>
            {
                _logger.LogWarning("JoinLobby: failed to acquire lock for lobby {LobbyId}", request.LobbyId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            ct: ct);
    }

    private async Task<CommandResult> ExecuteJoinAsync(JoinLobbyRequest request, string playerId, string? userName, CancellationToken ct)
    {
        var isBanned = await _banStore.IsPlayerBannedAsync(request.LobbyId, playerId, ct).ConfigureAwait(false);
        if (isBanned)
        {
            _logger.LogWarning("JoinLobby rejected: player {PlayerId} is banned from lobby {LobbyId}", playerId, request.LobbyId);
            return new CommandResult(false, SyncroReasonCode.Banned, "You are banned from this lobby");
        }

        var hostId = await _hostStore.GetHostAsync(request.LobbyId, ct).ConfigureAwait(false);
        if (hostId is null)
        {
            _logger.LogWarning("JoinLobby: lobby {LobbyId} not found (may have expired)", request.LobbyId);
            return new CommandResult(false, SyncroReasonCode.NotFound, "Lobby not found or expired");
        }
        var isHost = hostId == playerId;

        var snapshot = await _gameDirectory.GetSnapshotAsync(request.LobbyId, ct).ConfigureAwait(false);
        var activeGame = snapshot.ActiveGame;

        var existing = await _playerDirectory.GetPlayerAsync(request.LobbyId, playerId, ct).ConfigureAwait(false);
        var role = existing?.Role == LobbyPlayerRole.Playing && activeGame?.IsActive == true
            ? LobbyPlayerRole.Playing
            : _roleAssigner.DetermineRole(activeGame, playerId);

        var joinedAt = existing?.JoinedAt ?? DateTimeOffset.UtcNow;
        var resolvedUserName = !string.IsNullOrWhiteSpace(userName) ? userName : existing?.UserName;
        var preservedReady = activeGame?.IsActive != true && (existing?.IsReady ?? false);

        var player = new LobbyPlayer(playerId, resolvedUserName, isHost, role, joinedAt, preservedReady);
        var lobbyTtl = _optionsMonitor.CurrentValue.LobbyTtl;
        await _playerDirectory.AddPlayerAsync(request.LobbyId, player, lobbyTtl, ct).ConfigureAwait(false);
        await _lobbyDirectory.RefreshTtlAsync(request.LobbyId, lobbyTtl, ct).ConfigureAwait(false);

        // If this shard took over an active game (e.g. after shard failover), ensure its timers are scheduled locally
        if (activeGame?.IsActive == true &&
            _gameStateStore is not null &&
            _runtimeRegistry is not null &&
            _timerExecutor is not null &&
            _runtimeRegistry.TryGetRuntime(activeGame.GameType, out var runtime))
        {
            var gameState = await _gameStateStore.LoadAsync(activeGame.GameId, ct).ConfigureAwait(false);
            if (gameState is not null && gameState.Status == SyncroGameStatus.Running)
            {
                _timerExecutor.ScheduleIfNeeded(runtime, gameState, request.LobbyId);
            }
        }

        var players = await _playerDirectory.GetPlayersAsync(request.LobbyId, ct).ConfigureAwait(false);
        await _lobbyBroadcaster.BroadcastLobbyPlayersUpdatedAsync(
            request.LobbyId,
            new LobbyPlayersUpdated(request.LobbyId, players),
            ct).ConfigureAwait(false);

        await _lateJoinerSync.SyncAsync(playerId, activeGame, role, snapshot, ct).ConfigureAwait(false);

        _logger.LogDebug("Player {PlayerId} joined lobby {LobbyId} as {Role} (isHost={IsHost})", playerId, request.LobbyId, role, isHost);
        return new CommandResult(true, SyncroReasonCode.Ok, "Joined lobby");
    }
}
