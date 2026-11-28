using Serilog;
using Serilog.Events;
using StackExchange.Redis;
using Syncro.AspNetCore.SignalR;
using Syncro.Example.Games;
using Syncro.Persistence.Redis;
using Syncro.Server;
using Syncro.Server.Core;

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, services, cfg) => cfg
        .MinimumLevel.Verbose()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

    builder.Host.UseDefaultServiceProvider(options =>
    {
        options.ValidateScopes = true;
        options.ValidateOnBuild = true;
    });

    var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options =>
        options.AddPolicy("SyncroPolicy", policy =>
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials()));

    builder.Services.AddSyncroRedis();
    builder.Services.AddSyncroSignalR();
    builder.Services.AddSyncroJwtAuthentication();
    builder.Services.AddSyncroGamesFromAssembly(typeof(ArithmeticGame).Assembly);

    var app = builder.Build();

    _ = app.Services.GetRequiredService<IConnectionMultiplexer>();

    app.UseCors("SyncroPolicy");
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapSyncroHub();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
