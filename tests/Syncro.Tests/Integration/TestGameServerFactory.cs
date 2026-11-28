using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Syncro.AspNetCore.SignalR;
using Syncro.Contracts;
using Syncro.Example.Games;
using Syncro.Persistence.Abstractions;
using Syncro.Server;
using Syncro.Server.Core;

namespace Syncro.Tests.Integration;

public sealed class TestGameServerFactory : IAsyncDisposable, IDisposable
{
    public const string TestSigningKey = "test-signing-key-that-is-at-least-32-characters-long!";
    public const string TestAudience = "test-server";
    public const string TestIssuer = "test-issuer";

    private static readonly SymmetricSecurityKey s_signingKey =
        new(Encoding.UTF8.GetBytes(TestSigningKey));

    private IHost? _host;
    private string? _serverUrl;

    public IServiceProvider Services => GetHost().Services;

    private IHost GetHost()
    {
        GetServerUrl();
        return _host!;
    }

    internal string GetServerUrl()
    {
        if (_serverUrl is not null)
            return _serverUrl;

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { Args = Array.Empty<string>() });

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = TestSigningKey,
            ["Jwt:Issuer"] = TestIssuer,
            ["Shard:InstanceId"] = TestAudience,
        });

        // Uses real built-in InMemory stores + real GameTimerExecutor + real AddSyncroJwtAuthentication!
        builder.Services.AddSyncroSignalR();
        builder.Services.AddSyncroJwtAuthentication();
        builder.Services.Configure<Microsoft.AspNetCore.SignalR.HubOptions>(o => o.EnableDetailedErrors = true);
        builder.Services.AddSyncroGamesFromAssembly(typeof(ArithmeticGame).Assembly);

        var app = builder.Build();

        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapSyncroHub();

        _host = app;
        app.Start();

        var server = _host.Services.GetRequiredService<IServer>();
        var addressFeature = server.Features.Get<IServerAddressesFeature>()!;
        _serverUrl = addressFeature.Addresses.First().TrimEnd('/');

        return _serverUrl;
    }

    public async Task<HubConnection> CreateHubConnectionAsync(string playerId, Guid lobbyId, string? userName = null)
    {
        var token = GenerateToken(playerId, lobbyId, userName);
        var serverUrl = GetServerUrl();

        var connection = new HubConnectionBuilder()
            .WithUrl($"{serverUrl}/syncro?access_token={Uri.EscapeDataString(token)}")
            .Build();

        await connection.StartAsync();
        return connection;
    }

    public HubConnection CreateHubConnectionWithoutToken()
    {
        var serverUrl = GetServerUrl();
        return new HubConnectionBuilder()
            .WithUrl($"{serverUrl}/syncro")
            .Build();
    }

    public void SetupLobby(Guid lobbyId, string hostPlayerId, string inviteCode = "INVITE12")
    {
        var lobbyDir = Services.GetRequiredService<ILobbyDirectory>();
        lobbyDir.CreateLobbyAsync(
            lobbyId,
            hostPlayerId,
            TestAudience,
            GetServerUrl(),
            inviteCode,
            TimeSpan.FromHours(1)).GetAwaiter().GetResult();
    }

    internal static string GenerateToken(string playerId, Guid lobbyId, string? userName)
    {
        var claims = new Dictionary<string, object>
        {
            [SyncroClaimTypes.PlayerId] = playerId,
            [SyncroClaimTypes.LobbyId] = lobbyId.ToString(),
        };
        if (userName is not null)
            claims[SyncroClaimTypes.UserName] = userName;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = TestIssuer,
            Audience = TestAudience,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(s_signingKey, SecurityAlgorithms.HmacSha256),
            Claims = claims,
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public void Dispose()
    {
        _host?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
    }
}
