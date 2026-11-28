using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Syncro.AspNetCore.Directory;
using Syncro.Contracts;

namespace Syncro.Tests.Integration;

public sealed class DirectoryApiIntegrationTests : IClassFixture<TestDirectoryFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly TestDirectoryFactory _factory;

    public DirectoryApiIntegrationTests(TestDirectoryFactory factory)
    {
        _factory = factory;
    }

    private static StringContent JsonBody<T>(T value)
        => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static async Task<CreateLobbyResponse> CreateLobbyAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest("TestPlayer")));
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<CreateLobbyResponse>(content, JsonOptions)!;
    }

    // ──────────────────────────────────────────────
    // a) CreateLobby – guest flow: cookie + connection
    // ──────────────────────────────────────────────
    [Fact]
    public async Task CreateLobby_Guest_ReturnsCookieAndConnection()
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest("TestPlayer")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, c => c.Contains("syncro_guest_id="));

        var body = JsonSerializer.Deserialize<CreateLobbyResponse>(
            await response.Content.ReadAsStringAsync(), JsonOptions)!;

        Assert.NotNull(body.Connection);
        Assert.NotEmpty(body.Connection.ConnectionToken);
        Assert.NotEqual(Guid.Empty, body.Connection.LobbyId);
        Assert.NotEmpty(body.Connection.PlayerId);
        Assert.True(body.Connection.IsGuest);
        Assert.Equal("http://localhost:5000", body.Connection.ServerBaseUrl);
    }

    // ──────────────────────────────────────────────
    // b) CreateLobby – JWT contains "sub" and "lobbyId"
    // ──────────────────────────────────────────────
    [Fact]
    public async Task CreateLobby_ReturnsValidJwt()
    {
        using var client = _factory.CreateClient();
        var lobby = await CreateLobbyAsync(client);

        var handler = new JsonWebTokenHandler();
        var token = handler.ReadJsonWebToken(lobby.Connection.ConnectionToken);

        // "sub" claim = PlayerId
        Assert.NotNull(token.Subject);
        Assert.NotEmpty(token.Subject);
        Assert.Equal(lobby.Connection.PlayerId, token.Subject);

        // "lobbyId" claim
        Assert.True(token.TryGetPayloadValue<string>(SyncroClaimTypes.LobbyId, out var lobbyIdFromToken));
        Assert.Equal(lobby.Connection.LobbyId.ToString(), lobbyIdFromToken);
    }

    // ──────────────────────────────────────────────
    // c) CreateLobby – invite code is 8 valid chars
    // ──────────────────────────────────────────────
    [Fact]
    public async Task CreateLobby_ReturnsInviteCode()
    {
        using var client = _factory.CreateClient();
        var lobby = await CreateLobbyAsync(client);

        Assert.Equal(InviteCodeGenerator.CodeLength, lobby.InviteCode.Length);
        Assert.All(lobby.InviteCode, c => Assert.Contains(c, InviteCodeGenerator.Alphabet));
    }

    // ──────────────────────────────────────────────
    // d) GetServer by lobbyId
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_ByLobbyId_ReturnsConnection()
    {
        using var client = _factory.CreateClient();
        var lobby = await CreateLobbyAsync(client);

        var request = new GetServerRequest(LobbyId: lobby.Connection.LobbyId, UserName: "TestPlayer");
        var response = await client.PostAsync("/api/server", JsonBody(request));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = JsonSerializer.Deserialize<DirectoryServerResponse>(
            await response.Content.ReadAsStringAsync(), JsonOptions)!;

        Assert.Equal(lobby.Connection.LobbyId, result.Connection.LobbyId);
        Assert.Equal("http://localhost:5000", result.Connection.ServerBaseUrl);
        Assert.NotEmpty(result.Connection.ConnectionToken);
    }

    // ──────────────────────────────────────────────
    // e) GetServer by invite code
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_ByInviteCode_ReturnsConnection()
    {
        using var client = _factory.CreateClient();
        var lobby = await CreateLobbyAsync(client);

        var request = new GetServerRequest(InviteCode: lobby.InviteCode, UserName: "TestPlayer");
        var response = await client.PostAsync("/api/server", JsonBody(request));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = JsonSerializer.Deserialize<DirectoryServerResponse>(
            await response.Content.ReadAsStringAsync(), JsonOptions)!;

        Assert.Equal(lobby.Connection.LobbyId, result.Connection.LobbyId);
    }

    // ──────────────────────────────────────────────
    // f) GetServer – invalid invite code → 400
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_InvalidInviteCode_Returns400()
    {
        using var client = _factory.CreateClient();
        var request = new GetServerRequest(InviteCode: "!!!!!!!!");
        var response = await client.PostAsync("/api/server", JsonBody(request));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ──────────────────────────────────────────────
    // g) GetServer – non-existent lobbyId → 404
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_NotFound_Returns404()
    {
        using var client = _factory.CreateClient();
        var request = new GetServerRequest(LobbyId: Guid.NewGuid(), UserName: "TestPlayer");
        var response = await client.PostAsync("/api/server", JsonBody(request));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ──────────────────────────────────────────────
    // h) GetServer – empty body → 400
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_NoParams_Returns400()
    {
        using var client = _factory.CreateClient();
        var request = new GetServerRequest();
        var response = await client.PostAsync("/api/server", JsonBody(request));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ──────────────────────────────────────────────
    // i) CreateLobby rate limit – 11th request → 429
    // ──────────────────────────────────────────────
    [Fact]
    public async Task CreateLobby_RateLimited_Returns429()
    {
        // Fresh factory so the rate limiter starts clean
        var freshFactory = new TestDirectoryFactory();
        await freshFactory.InitializeAsync();
        try
        {
            using var client = freshFactory.CreateClient();

            for (int i = 0; i < 10; i++)
            {
                var r = await client.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest("TestPlayer")));
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            var last = await client.PostAsync("/api/lobbies", JsonBody(new CreateLobbyRequest("TestPlayer")));
            Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        }
        finally
        {
            await freshFactory.DisposeAsync();
        }
    }

    // ──────────────────────────────────────────────
    // j) GetServer rate limit – 31st request → 429
    // ──────────────────────────────────────────────
    [Fact]
    public async Task GetServer_RateLimited_Returns429()
    {
        // Fresh factory so the rate limiter starts clean
        var freshFactory = new TestDirectoryFactory();
        await freshFactory.InitializeAsync();
        try
        {
            using var client = freshFactory.CreateClient();

            // Create a lobby to have a valid lobbyId
            var lobby = await CreateLobbyAsync(client);

            var request = new GetServerRequest(LobbyId: lobby.Connection.LobbyId, UserName: "TestPlayer");
            for (int i = 0; i < 30; i++)
            {
                var r = await client.PostAsync("/api/server", JsonBody(request));
                Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            }

            var last = await client.PostAsync("/api/server", JsonBody(request));
            Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        }
        finally
        {
            await freshFactory.DisposeAsync();
        }
    }
}
