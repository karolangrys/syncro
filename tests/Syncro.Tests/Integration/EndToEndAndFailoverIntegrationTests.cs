using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Syncro.AspNetCore.Directory;
using Syncro.Contracts;
using Syncro.Example.Games;
using Syncro.Persistence.Abstractions;
using Syncro.Server;
using Syncro.Server.Core;

namespace Syncro.Tests.Integration;

public sealed class EndToEndAndFailoverIntegrationTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static StringContent JsonBody<T>(T value)
        => new(JsonSerializer.Serialize(value, WebJson), Encoding.UTF8, "application/json");

    [Fact]
    public async Task AllInOneSingleHost_ZeroConfig_CreateLobby_StartGame_RealTimers_AndSpoofProtection()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = Array.Empty<string>() });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        // Zero Redis, zero ShardServers, zero manual Jwt:Key!
        builder.Services.AddSyncroServer();
        builder.Services.AddSyncroGamesFromAssembly(typeof(ArithmeticGame).Assembly);

        await using var app = builder.Build();
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSyncro();

        await app.StartAsync();

        var server = app.Services.GetRequiredService<IServer>();
        var baseUrl = server.Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');

        using var handler = new HttpClientHandler { UseCookies = true };
        using var http = new HttpClient(handler) { BaseAddress = new Uri(baseUrl) };

        // 1. Optional blank UserName works (200 OK, assigns Guest-XXXX)
        var createResp = await http.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest(null)));
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        var created = JsonSerializer.Deserialize<CreateLobbyResponse>(await createResp.Content.ReadAsStringAsync(), WebJson)!;
        Assert.Equal(baseUrl, created.Connection.ServerBaseUrl);

        // 2. Token refresh WITHOUT userName works (200 OK) AND returns inviteCode
        var refreshResp = await http.PostAsync("/api/server", JsonBody(new GetServerRequest(LobbyId: created.Connection.LobbyId)));
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var refreshed = JsonSerializer.Deserialize<DirectoryServerResponse>(await refreshResp.Content.ReadAsStringAsync(), WebJson)!;
        Assert.Equal(created.InviteCode, refreshed.InviteCode);

        // 3. Connect to SignalR hub on the same single host and start game with real server timers
        await using var hub = new HubConnectionBuilder()
            .WithUrl($"{created.Connection.ServerBaseUrl}/syncro?access_token={Uri.EscapeDataString(refreshed.Connection.ConnectionToken)}")
            .Build();

        var playingPhaseTcs = new TaskCompletionSource<PublicStateUpdated>();
        var gameFinishedTcs = new TaskCompletionSource<GameFinished>();

        hub.On<PublicStateUpdated>(SyncroEvents.PublicStateUpdated, evt =>
        {
            if (evt.State.TryGetProperty("phase", out var p) && p.GetString() == "playing")
                playingPhaseTcs.TrySetResult(evt);
        });
        hub.On<GameFinished>(SyncroEvents.GameFinished, evt => gameFinishedTcs.TrySetResult(evt));

        await hub.StartAsync();
        var joinCmd = await hub.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(created.Connection.LobbyId));
        Assert.True(joinCmd.Success);

        var startCmd = await hub.InvokeAsync<CommandResult>(
            "StartGame",
            new StartGameRequest(created.Connection.LobbyId, "arithmetic", "{\"difficulty\":\"easy\",\"durationSeconds\":5}"));
        Assert.True(startCmd.Success);

        var gameId = startCmd.Payload!.Value.GetProperty("gameId").GetGuid();

        // 4. Attempting to spoof timer name "game_end" via SendAction MUST be rejected!
        var spoofAck = await hub.InvokeAsync<ActionAck>(
            "SendAction",
            new SendActionRequest(created.Connection.LobbyId, gameId, "game_end", null));
        Assert.False(spoofAck.Accepted);

        // 5. Real server timer transitions game from "countdown" -> "playing" automatically (~3s)
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        cts.Token.Register(() => playingPhaseTcs.TrySetCanceled());
        var playingUpdate = await playingPhaseTcs.Task;
        Assert.Equal(gameId, playingUpdate.GameId);
    }

    [Fact]
    public async Task Directory_ShardFailover_ReRoutesDeadShardLobbyToHealthyShard_AndBlocksBannedPlayers()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-signing-key-that-is-at-least-32-characters-long!!",
            ["Jwt:Issuer"] = "syncro",
            ["Directory:ShardServers:0:Id"] = "shard-1",
            ["Directory:ShardServers:0:BaseUrl"] = "http://shard1.local",
            ["Directory:ShardServers:1:Id"] = "shard-2",
            ["Directory:ShardServers:1:BaseUrl"] = "http://shard2.local",
        });

        builder.Services.AddSyncroDirectory();

        await using var app = builder.Build();
        app.MapSyncroDirectoryApi();
        await app.StartAsync();

        var shardHealth = app.Services.GetRequiredService<IShardHealthRegistry>();
        var ownership = app.Services.GetRequiredService<IOwnershipStore>();
        var banStore = app.Services.GetRequiredService<ILobbyBanStore>();

        // Initially only shard-1 is reporting heartbeats
        await shardHealth.ReportHeartbeatAsync("shard-1", TimeSpan.FromMinutes(1));

        using var client = app.GetTestClient();
        var createResp = await client.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest("Alice")));
        createResp.EnsureSuccessStatusCode();
        var setCookies = createResp.Headers.GetValues("Set-Cookie")
            .Select(h => h.Split(';')[0])
            .ToArray();
        client.DefaultRequestHeaders.Add("Cookie", string.Join("; ", setCookies));

        var created = JsonSerializer.Deserialize<CreateLobbyResponse>(await createResp.Content.ReadAsStringAsync(), WebJson)!;

        Assert.Equal("http://shard1.local", created.Connection.ServerBaseUrl);
        var lobbyId = created.Connection.LobbyId;
        await ownership.TryAcquireAsync(lobbyId, "shard-1", TimeSpan.FromMinutes(1));

        // Simulate shard-1 crash and shard-2 coming online
        await shardHealth.RemoveHeartbeatAsync("shard-1");
        await shardHealth.ReportHeartbeatAsync("shard-2", TimeSpan.FromMinutes(1));

        var failoverResp = await client.PostAsync("/api/server", JsonBody(new GetServerRequest(LobbyId: lobbyId)));
        Assert.Equal(HttpStatusCode.OK, failoverResp.StatusCode);
        var failedOver = JsonSerializer.Deserialize<DirectoryServerResponse>(await failoverResp.Content.ReadAsStringAsync(), WebJson)!;

        // Directory automatically re-routed lobby to shard-2 AND released dead shard-1's ownership lock!
        Assert.Equal("http://shard2.local", failedOver.Connection.ServerBaseUrl);
        Assert.Null(await ownership.GetOwnerAsync(lobbyId));

        // Now ban this player -> POST /api/server returns 403 Forbidden with BANNED reason code
        await banStore.BanPlayerAsync(lobbyId, created.Connection.PlayerId, TimeSpan.FromHours(1));
        var bannedResp = await client.PostAsync("/api/server", JsonBody(new GetServerRequest(LobbyId: lobbyId)));
        Assert.Equal(HttpStatusCode.Forbidden, bannedResp.StatusCode);
        var bannedJson = await bannedResp.Content.ReadAsStringAsync();
        Assert.Contains("BANNED", bannedJson);
    }

    [Fact]
    public async Task MultiTabConnections_ClosingFirstTab_KeepsPlayerInLobby()
    {
        await using var factory = new TestGameServerFactory();
        var lobbyId = Guid.NewGuid();
        factory.SetupLobby(lobbyId, "host-player");

        await using var tab1 = await factory.CreateHubConnectionAsync("host-player", lobbyId, "Host");
        await using var tab2 = await factory.CreateHubConnectionAsync("host-player", lobbyId, "Host");
        await using var observer = await factory.CreateHubConnectionAsync("observer", lobbyId, "Observer");

        var playerLeftFired = false;
        observer.On<PlayerLeft>(SyncroEvents.PlayerLeft, msg =>
        {
            if (msg.PlayerId == "host-player")
                playerLeftFired = true;
        });

        await tab1.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        await tab2.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));
        await observer.InvokeAsync<CommandResult>("JoinLobby", new JoinLobbyRequest(lobbyId));

        // Close Tab 1 while Tab 2 stays connected
        await tab1.StopAsync();
        await Task.Delay(250);

        Assert.False(playerLeftFired);
        var playerDir = factory.Services.GetRequiredService<ILobbyPlayerDirectory>();
        Assert.NotNull(await playerDir.GetPlayerAsync(lobbyId, "host-player"));
    }
}
