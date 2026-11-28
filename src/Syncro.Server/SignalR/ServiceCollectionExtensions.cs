using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Syncro.Server;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Core;
using Syncro.Server.Core.Cleanup;

namespace Syncro.AspNetCore.SignalR;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Syncro core services, SignalR hub services, and shard heartbeat publishing.
    /// Call <see cref="EndpointRouteBuilderExtensions.MapSyncroHub"/> on the app to map the hub endpoint.
    /// </summary>
    public static IServiceCollection AddSyncroSignalR(this IServiceCollection services)
    {
        services.AddSyncroCore();
        services.AddSignalR();
        services.TryAddSingleton<ILobbyBroadcaster, SignalRLobbyBroadcaster>();
        services.TryAddSingleton<IGameStateBroadcaster, SignalRGameStateBroadcaster>();
        services.TryAddSingleton<IConnectionLobbyTracker, ConnectionLobbyTracker>();
        services.AddHostedService<ShardHeartbeatService>();

        // Fallback policy if caller configured custom default JWT auth instead of AddSyncroJwtAuthentication()
        services.AddAuthorization();
        services.AddOptions<AuthorizationOptions>()
            .Configure(opts =>
            {
                if (opts.GetPolicy(SyncroAuthenticationDefaults.HubAuthorizationPolicy) is null)
                {
                    opts.AddPolicy(SyncroAuthenticationDefaults.HubAuthorizationPolicy, policy =>
                        policy.RequireAuthenticatedUser());
                }
            });

        return services;
    }
}
