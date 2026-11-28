using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.InMemory;

namespace Syncro.AspNetCore.Directory;

public static class ServiceCollectionExtensions
{
    internal const string CreateLobbyPolicy = "syncro_create_lobby";
    internal const string GetServerPolicy   = "syncro_get_server";

    /// <summary>
    /// Registers Syncro Directory services (token service, shard selector, identity resolver, options,
    /// and in-memory store fallbacks if Redis has not been registered).
    /// </summary>
    public static IServiceCollection AddSyncroDirectory(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .ValidateOnStart();
        services.AddOptions<DirectoryOptions>()
            .BindConfiguration(DirectoryOptions.Section)
            .ValidateOnStart();
        services.AddOptions<SyncroOptions>()
            .BindConfiguration(SyncroOptions.Section);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DirectoryOptions>, DirectoryOptionsValidator>());

        // In-memory store fallbacks so Directory works standalone without Redis
        services.TryAddSingleton<InMemoryLobbyStore>();
        services.TryAddSingleton<ILobbyDirectory>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<ILobbyHostStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<ILobbyRoutingStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<IInviteCodeStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<InMemoryLobbyBanStore>();
        services.TryAddSingleton<ILobbyBanStore>(sp => sp.GetRequiredService<InMemoryLobbyBanStore>());
        services.TryAddSingleton<InMemoryOwnershipStore>();
        services.TryAddSingleton<IOwnershipStore>(sp => sp.GetRequiredService<InMemoryOwnershipStore>());
        services.TryAddSingleton<InMemoryShardHealthRegistry>();
        services.TryAddSingleton<IShardHealthRegistry>(sp => sp.GetRequiredService<InMemoryShardHealthRegistry>());

        // Use TryAddSingleton so custom resolvers/selectors registered earlier are preserved
        services.TryAddSingleton<ITokenService, TokenService>();
        services.TryAddSingleton<IShardSelector, ShardSelector>();
        services.TryAddSingleton<IPlayerIdentityResolver, GuestCookiePlayerIdentityResolver>();
        services.TryAddSingleton<DirectoryEndpoints>();

        return services;
    }

    public static IServiceCollection AddSyncroDirectoryRateLimiting(
        this IServiceCollection services,
        int createLobbyPerMinute = 10,
        int getServerPerMinute   = 30)
    {
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(CreateLobbyPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit          = createLobbyPerMinute,
                        Window               = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit           = 0,
                    }));

            options.AddPolicy(GetServerPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit          = getServerPerMinute,
                        Window               = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit           = 0,
                    }));

            options.RejectionStatusCode = 429;
        });

        return services;
    }
}
