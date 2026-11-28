using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Abstractions.Services;

namespace Syncro.AspNetCore.SignalR;

[Authorize(Policy = SyncroAuthenticationDefaults.HubAuthorizationPolicy)]
public sealed class SyncroHub : Hub
{
    private readonly ILobbyJoinService _lobbyJoin;
    private readonly ILobbyLeaveService _lobbyLeave;
    private readonly IHostTransferService _hostTransfer;
    private readonly IGameCommandService _gameService;
    private readonly IGameQueryService _gameQueryService;
    private readonly ILobbyPlayerManagementService _playerManagement;
    private readonly IConnectionLobbyTracker _connectionTracker;
    private readonly ILogger<SyncroHub> _logger;

    public SyncroHub(
        ILobbyJoinService lobbyJoin,
        ILobbyLeaveService lobbyLeave,
        IHostTransferService hostTransfer,
        IGameCommandService gameService,
        IGameQueryService gameQueryService,
        ILobbyPlayerManagementService playerManagement,
        IConnectionLobbyTracker connectionTracker,
        ILogger<SyncroHub> logger)
    {
        _lobbyJoin = lobbyJoin;
        _lobbyLeave = lobbyLeave;
        _hostTransfer = hostTransfer;
        _gameService = gameService;
        _gameQueryService = gameQueryService;
        _playerManagement = playerManagement;
        _connectionTracker = connectionTracker;
        _logger = logger;
    }

    private const int MaxUserNameLength = 32;

    private string PlayerId => ResolvePlayerId();

    private string ResolvePlayerId() =>
        Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? Context.User?.FindFirst(SyncroClaimTypes.PlayerId)?.Value
        ?? throw new HubException("Missing player identity claim");

    private string? UserName => Context.User?.FindFirst(SyncroClaimTypes.UserName)?.Value;

    private Guid? TokenLobbyId
    {
        get
        {
            var s = Context.User?.FindFirst(SyncroClaimTypes.LobbyId)?.Value;
            return Guid.TryParse(s, out var id) ? id : null;
        }
    }

    public override async Task OnConnectedAsync()
    {
        var rawUserName = UserName;
        if (rawUserName is not null && rawUserName.Length > MaxUserNameLength)
        {
            _logger.LogWarning(
                "Connection rejected: userName claim length {Length} exceeds {Max} chars for player {PlayerId}",
                rawUserName.Length, MaxUserNameLength, PlayerId);
            throw new HubException($"userName exceeds maximum length of {MaxUserNameLength} characters");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, SyncroGroups.Player(PlayerId));
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            var playerId = PlayerId;
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, SyncroGroups.Player(playerId));
            if (_connectionTracker.TryRemove(Context.ConnectionId, out var lobbyId, out _))
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, SyncroGroups.Lobby(lobbyId));
                // Only mark player disconnected if they have no other open tabs/sockets in the lobby
                if (!_connectionTracker.HasActiveConnections(lobbyId, playerId))
                {
                    await _lobbyLeave.HandleDisconnectAsync(lobbyId, playerId);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during disconnect cleanup for connection {ConnectionId}", Context.ConnectionId);
        }
        finally
        {
            await base.OnDisconnectedAsync(exception);
        }
    }

    [HubMethodName("JoinLobby")]
    public async Task<CommandResult> JoinLobby(JoinLobbyRequest request)
    {
        var ct = Context.ConnectionAborted;
        var playerId = PlayerId;
        var previousLobbyId = _connectionTracker.Get(Context.ConnectionId);
        if (previousLobbyId.HasValue && previousLobbyId.Value != request.LobbyId)
        {
            _connectionTracker.TryRemove(Context.ConnectionId, out _, out _);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, SyncroGroups.Lobby(previousLobbyId.Value));
            if (!_connectionTracker.HasActiveConnections(previousLobbyId.Value, playerId))
                await _lobbyLeave.LeaveAsync(previousLobbyId.Value, playerId, ct);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, SyncroGroups.Lobby(request.LobbyId));
        var result = await _lobbyJoin.JoinLobbyAsync(request, playerId, UserName, TokenLobbyId, ct);
        if (result.Success)
        {
            _connectionTracker.Set(Context.ConnectionId, request.LobbyId, playerId);
        }
        else
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, SyncroGroups.Lobby(request.LobbyId));
        }
        return result;
    }

    [HubMethodName("LeaveLobby")]
    public async Task<CommandResult> LeaveLobby(LeaveLobbyRequest request)
    {
        if (!TokenLobbyValidator.IsValid(TokenLobbyId, request.LobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        var playerId = PlayerId;
        var playerConnections = _connectionTracker.RemovePlayerConnections(request.LobbyId, playerId);
        foreach (var connId in playerConnections)
            await Groups.RemoveFromGroupAsync(connId, SyncroGroups.Lobby(request.LobbyId));

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, SyncroGroups.Lobby(request.LobbyId));
        await _lobbyLeave.LeaveAsync(request.LobbyId, playerId, Context.ConnectionAborted);
        return new CommandResult(true, SyncroReasonCode.Ok);
    }

    [HubMethodName("TransferOwnership")]
    public Task<CommandResult> TransferOwnership(Guid lobbyId, string targetPlayerId) =>
        _hostTransfer.TransferOwnershipAsync(lobbyId, PlayerId, targetPlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("ToggleReady")]
    public Task<CommandResult> ToggleReady(Guid lobbyId, bool isReady) =>
        _playerManagement.ToggleReadyAsync(lobbyId, PlayerId, isReady, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("KickPlayer")]
    public async Task<CommandResult> KickPlayer(Guid lobbyId, string targetPlayerId)
    {
        var result = await _playerManagement.KickPlayerAsync(lobbyId, targetPlayerId, PlayerId, TokenLobbyId, Context.ConnectionAborted);
        if (result.Success)
        {
            var kickedConnections = _connectionTracker.RemovePlayerConnections(lobbyId, targetPlayerId);
            foreach (var connId in kickedConnections)
            {
                await Groups.RemoveFromGroupAsync(connId, SyncroGroups.Lobby(lobbyId));
            }
        }
        return result;
    }

    [HubMethodName("GetLobbyGamesSnapshot")]
    public Task<CommandResult> GetLobbyGamesSnapshot(Guid lobbyId) =>
        _gameQueryService.GetLobbyGamesSnapshotAsync(lobbyId, PlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("StartGame")]
    public Task<CommandResult> StartGame(StartGameRequest request) =>
        _gameService.StartGameAsync(request, PlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("RequestFullState")]
    public Task<CommandResult> RequestFullState(RequestFullStateRequest request) =>
        _gameQueryService.RequestFullStateAsync(request, PlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("GetGameEvents")]
    public Task<CommandResult> GetGameEvents(GetGameEventsRequest request) =>
        _gameQueryService.GetGameEventsAsync(request, PlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("SendAction")]
    public Task<ActionAck> SendAction(SendActionRequest request) =>
        _gameService.SendActionAsync(request, PlayerId, TokenLobbyId, Context.ConnectionAborted);

    [HubMethodName("AbortGame")]
    public Task<CommandResult> AbortGame(Guid lobbyId, Guid gameId) =>
        _gameService.AbortGameAsync(lobbyId, gameId, PlayerId, TokenLobbyId, Context.ConnectionAborted);
}
