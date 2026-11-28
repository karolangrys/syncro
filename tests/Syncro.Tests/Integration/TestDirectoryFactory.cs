using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Syncro.AspNetCore.Directory;

namespace Syncro.Tests.Integration;

public sealed class TestDirectoryFactory : IAsyncLifetime
{
    private WebApplication? _app;

    public IServiceProvider Services => _app!.Services;

    public HttpClient CreateClient()
        => _app!.GetTestClient();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-signing-key-that-is-at-least-32-characters-long!!",
            ["Jwt:Issuer"] = "test",
            ["Directory:ShardServers:0:Id"] = "test-server",
            ["Directory:ShardServers:0:BaseUrl"] = "http://localhost:5000",
        });

        builder.Services.AddSyncroDirectory();
        builder.Services.AddSyncroDirectoryRateLimiting();

        _app = builder.Build();
        _app.UseRateLimiter();
        _app.MapSyncroDirectoryApi();

        await _app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_app != null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }
}
