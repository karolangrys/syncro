using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Syncro.Contracts;

namespace Syncro.Tests.Integration;

public sealed class SyncroHubIntegrationTests : IAsyncLifetime
{
    private readonly TestGameServerFactory _factory = new();
    private readonly List<HubConnection> _connections = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var conn in _connections)
        {
            try { await conn.DisposeAsync(); } catch { }
        }
        await _factory.DisposeAsync();
    }

    private async Task<HubConnection> ConnectAsync(string playerId, Guid lobbyId, string? userName = null)
    {
        var conn = await _factory.CreateHubConnectionAsync(playerId, lobbyId, userName);
        _connections.Add(conn);
        return conn;
    }

    private static async Task<T> WaitForCallback<T>(TaskCompletionSource<T> tcs, int timeoutMs = 5000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        cts.Token.Register(() => tcs.TrySetCanceled());
        return await tcs.Task;
    }

    // ─── Auth ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Connect_WithValidToken_Succeeds()
    {
        var lobbyId = Guid.NewGuid();
        var conn = await ConnectAsync("player-1", lobbyId);
        Assert.Equal(HubConnectionState.Connected, conn.State);
    }

    [Fact]
    public async Task Connect_WithoutToken_Rejected()
    {
        var conn = _factory.CreateHubConnectionWithoutToken();
        _connections.Add(conn);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => conn.StartAsync());
        Assert.Contains("401", ex.Message + ex.InnerException?.Message);
    }

    // ─── JoinLobby ────────────────────────────────────────────────────────

    [Fact]
    public async Task JoinLobby_HappyPath_SecondPlayerReceivesPlayersUpdated()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-1";
        const string player2 = "player-2-join";
        _factory.SetupLobby(lobbyId, hostId);

        // Host joins first
        var hostConn = await ConnectAsync(hostId, lobbyId, "Host");
        var hostJoin = await hostConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        Assert.True(hostJoin.Success);

        // Register callback on host BEFORE player2 joins — host is already in the group
        var tcs = new TaskCompletionSource<LobbyPlayersUpdated>();
        hostConn.On<LobbyPlayersUpdated>(SyncroEvents.LobbyPlayersUpdated, msg =>
        {
            if (msg.Players.Any(p => p.PlayerId == player2))
                tcs.TrySetResult(msg);
        });

        // Player2 joins
        var playerConn = await ConnectAsync(player2, lobbyId, "Player2");
        var playerJoin = await playerConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        Assert.True(playerJoin.Success);

        // Host should receive the updated players list including player2
        var update = await WaitForCallback(tcs);
        Assert.Equal(lobbyId, update.LobbyId);
        Assert.Contains(update.Players, p => p.PlayerId == hostId);
        Assert.Contains(update.Players, p => p.PlayerId == player2);
    }

    [Fact]
    public async Task JoinLobby_TokenMismatch_ReturnsUnauthorized()
    {
        var lobbyId = Guid.NewGuid();
        var wrongLobbyId = Guid.NewGuid();
        _factory.SetupLobby(lobbyId, "host");

        var conn = await ConnectAsync("player-1", wrongLobbyId);
        var result = await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task LeaveLobby_Success()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-leave";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");

        var joinResult = await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        Assert.True(joinResult.Success);

        var leaveResult = await conn.InvokeAsync<CommandResult>("LeaveLobby", new LeaveLobbyRequest(lobbyId));
        Assert.True(leaveResult.Success);
    }

    // ─── StartGame ────────────────────────────────────────────────────────

    [Fact]
    public async Task StartGame_BroadcastsPublicState()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-start";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");

        var joinResult = await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        Assert.True(joinResult.Success);

        var publicTcs = new TaskCompletionSource<PublicStateUpdated>();
        conn.On<PublicStateUpdated>(SyncroEvents.PublicStateUpdated, msg => publicTcs.TrySetResult(msg));

        var startResult = await conn.InvokeAsync<CommandResult>(
            "StartGame", new StartGameRequest(lobbyId, "arithmetic"));
        Assert.True(startResult.Success);

        var publicState = await WaitForCallback(publicTcs);
        Assert.Equal(lobbyId, publicState.LobbyId);
        Assert.Equal("arithmetic", publicState.GameType);
    }

    // ─── SendAction ───────────────────────────────────────────────────────

    [Fact]
    public async Task SendAction_ReturnsNewRevision()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-action";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");
        await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var startResult = await conn.InvokeAsync<CommandResult>(
            "StartGame", new StartGameRequest(lobbyId, "arithmetic"));
        Assert.True(startResult.Success);

        var gameId = JsonSerializer.Deserialize<JsonElement>(
            startResult.Payload!.Value.GetRawText()).GetProperty("gameId").GetGuid();

        // Wait briefly for state to be published
        await Task.Delay(200);

        // JOIN_GAME is valid in the countdown phase and always returns a new revision
        var ack = await conn.InvokeAsync<ActionAck>(
            "SendAction", new SendActionRequest(lobbyId, gameId, "JOIN_GAME", null));

        Assert.True(ack.Accepted);
        Assert.True(ack.Revision > 0);
    }

    [Fact]
    public async Task SendAction_BroadcastsToLobbyGroup()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-broadcast";
        const string player2 = "player-2-broadcast";
        _factory.SetupLobby(lobbyId, hostId);

        var hostConn = await ConnectAsync(hostId, lobbyId, "Host");
        var playerConn = await ConnectAsync(player2, lobbyId, "Player2");

        await hostConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        await playerConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var startResult = await hostConn.InvokeAsync<CommandResult>(
            "StartGame", new StartGameRequest(lobbyId, "arithmetic"));
        Assert.True(startResult.Success);

        var gameId = JsonSerializer.Deserialize<JsonElement>(
            startResult.Payload!.Value.GetRawText()).GetProperty("gameId").GetGuid();

        await Task.Delay(200);

        var player2PublicTcs = new TaskCompletionSource<PublicStateUpdated>();
        playerConn.On<PublicStateUpdated>(SyncroEvents.PublicStateUpdated, msg => player2PublicTcs.TrySetResult(msg));

        // JOIN_GAME is valid in countdown phase and causes a public state update (leaderboard entry added)
        await hostConn.InvokeAsync<ActionAck>(
            "SendAction", new SendActionRequest(lobbyId, gameId, "JOIN_GAME", null));

        var update = await WaitForCallback(player2PublicTcs);
        Assert.Equal(gameId, update.GameId);
    }

    // ─── AbortGame ────────────────────────────────────────────────────────

    [Fact]
    public async Task AbortGame_BroadcastsGameAborted()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-abort";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");
        await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var startResult = await conn.InvokeAsync<CommandResult>(
            "StartGame", new StartGameRequest(lobbyId, "arithmetic"));
        Assert.True(startResult.Success);

        var gameId = JsonSerializer.Deserialize<JsonElement>(
            startResult.Payload!.Value.GetRawText()).GetProperty("gameId").GetGuid();

        var abortTcs = new TaskCompletionSource<GameAborted>();
        conn.On<GameAborted>(SyncroEvents.GameAborted, msg => abortTcs.TrySetResult(msg));

        var abortResult = await conn.InvokeAsync<CommandResult>("AbortGame", lobbyId, gameId);
        Assert.True(abortResult.Success);

        var aborted = await WaitForCallback(abortTcs);
        Assert.Equal(lobbyId, aborted.LobbyId);
        Assert.Equal(gameId, aborted.GameId);
    }

    // ─── Query ────────────────────────────────────────────────────────────

    [Fact]
    public async Task RequestFullState_ReturnsGameData()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-fullstate";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");
        await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var startResult = await conn.InvokeAsync<CommandResult>(
            "StartGame", new StartGameRequest(lobbyId, "arithmetic"));
        Assert.True(startResult.Success);

        var gameId = JsonSerializer.Deserialize<JsonElement>(
            startResult.Payload!.Value.GetRawText()).GetProperty("gameId").GetGuid();

        await Task.Delay(100);

        var fullState = await conn.InvokeAsync<CommandResult>(
            "RequestFullState", new RequestFullStateRequest(lobbyId, gameId));
        Assert.True(fullState.Success);
        Assert.NotNull(fullState.Payload);
    }

    [Fact]
    public async Task GetLobbyGamesSnapshot_ReturnsSnapshot()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-snapshot";
        _factory.SetupLobby(lobbyId, hostId);

        var conn = await ConnectAsync(hostId, lobbyId, "Host");
        await conn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var result = await conn.InvokeAsync<CommandResult>("GetLobbyGamesSnapshot", lobbyId);
        Assert.True(result.Success);
    }

    // ─── Disconnect ───────────────────────────────────────────────────────

    [Fact]
    public async Task Disconnect_HostTransfer_BroadcastsNewHost()
    {
        var lobbyId = Guid.NewGuid();
        const string hostId = "host-disc";
        const string player2 = "player-2-disc";
        _factory.SetupLobby(lobbyId, hostId);

        var hostConn = await ConnectAsync(hostId, lobbyId, "Host");
        var playerConn = await ConnectAsync(player2, lobbyId, "Player2");

        await hostConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        await playerConn.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        var playerUpdateTcs = new TaskCompletionSource<LobbyPlayersUpdated>();
        playerConn.On<LobbyPlayersUpdated>(SyncroEvents.LobbyPlayersUpdated, msg =>
        {
            if (msg.Players.Any(p => p.PlayerId == player2 && p.IsHost))
                playerUpdateTcs.TrySetResult(msg);
        });

        // Host disconnects
        await hostConn.StopAsync();

        var update = await WaitForCallback(playerUpdateTcs);
        Assert.Contains(update.Players, p => p.PlayerId == player2 && p.IsHost);
    }
}
