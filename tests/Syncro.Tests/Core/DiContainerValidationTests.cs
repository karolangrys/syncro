using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Syncro.Example.Games;
using Syncro.Server;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core;
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Timers;

namespace Syncro.Tests.Core;

public class DiContainerValidationTests
{
    [Fact]
    public void AddSyncroServer_InMemory_BuildsAndValidatesCompleteWebHostWithoutMocks()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = Array.Empty<string>() });
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });

        builder.Services.AddSyncroServer();
        builder.Services.AddSyncroGamesFromAssembly(typeof(ArithmeticGame).Assembly);

        using var app = builder.Build();

        Assert.NotNull(app.Services.GetRequiredService<IGameCommandService>());
        Assert.NotNull(app.Services.GetRequiredService<IGameQueryService>());
        Assert.NotNull(app.Services.GetRequiredService<ILobbyJoinService>());
        Assert.NotNull(app.Services.GetRequiredService<ILobbyLeaveService>());
        Assert.NotNull(app.Services.GetRequiredService<ILobbyPlayerManagementService>());
        Assert.NotNull(app.Services.GetRequiredService<IGameActionCore>());
        Assert.NotNull(app.Services.GetRequiredService<IGameTimerExecutor>());
    }
}
