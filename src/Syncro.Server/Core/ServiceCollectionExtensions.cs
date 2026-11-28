using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Authorization;
using Syncro.Server.Core.Cleanup;
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Handlers.Pipeline;
using Syncro.Server.Core.InMemory;
using Syncro.Server.Core.Locking;
using Syncro.Server.Core.Services;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSingletonAs<TImpl, TInterface>(this IServiceCollection services)
        where TImpl : class, TInterface
        where TInterface : class
    {
        services.AddSingleton<TImpl>();
        services.AddSingleton<TInterface>(sp => sp.GetRequiredService<TImpl>());
        return services;
    }

    public static IServiceCollection Decorate<TInterface, TDecorator>(this IServiceCollection services)
        where TInterface : class
        where TDecorator : class, TInterface
    {
        var wrappedDescriptor = services.LastOrDefault(s => s.ServiceType == typeof(TInterface))
            ?? throw new InvalidOperationException($"No service registered for {typeof(TInterface).Name}");

        services.Remove(wrappedDescriptor);

        services.Add(new ServiceDescriptor(typeof(TInterface), sp =>
        {
            var inner = wrappedDescriptor.ImplementationFactory != null
                ? (TInterface)wrappedDescriptor.ImplementationFactory(sp)
                : wrappedDescriptor.ImplementationInstance != null
                    ? (TInterface)wrappedDescriptor.ImplementationInstance
                    : (TInterface)ActivatorUtilities.CreateInstance(sp, wrappedDescriptor.ImplementationType!);

            return ActivatorUtilities.CreateInstance<TDecorator>(sp, inner);
        }, wrappedDescriptor.Lifetime));

        return services;
    }

    /// <summary>
    /// Registers the core Syncro server services along with complete in-memory persistence defaults
    /// (automatically overridden if <c>AddSyncroRedis()</c> is called before or after).
    /// </summary>
    public static IServiceCollection AddSyncroCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<SyncroOptions>()
            .BindConfiguration(SyncroOptions.Section)
            .PostConfigure<IConfiguration>((opts, config) =>
            {
                // Support legacy Syncro:ServerId if Shard:InstanceId wasn't explicitly set in configuration
                if (string.IsNullOrWhiteSpace(config[$"{SyncroOptions.Section}:{nameof(SyncroOptions.InstanceId)}"]) &&
                    !string.IsNullOrWhiteSpace(config["Syncro:ServerId"]))
                {
                    opts.InstanceId = config["Syncro:ServerId"]!;
                }
            })
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SyncroOptions>, SyncroOptionsValidator>());

        services.TryAddSingleton<IGameRuntimeRegistry, GameRuntimeRegistry>();
        services.TryAddSingleton<IGameTimerService, GameTimerService>();

        services.TryAddSingleton<InMemoryActionRateLimiter>();
        services.TryAddSingleton<IActionRateLimiter>(sp => sp.GetRequiredService<InMemoryActionRateLimiter>());
        services.TryAddSingleton<LobbyLockProvider>();
        services.TryAddSingleton<ILobbyLockProvider>(sp => sp.GetRequiredService<LobbyLockProvider>());
        services.TryAddSingleton<InMemoryTtlRefreshTracker>();
        services.TryAddSingleton<ITtlRefreshTracker>(sp => sp.GetRequiredService<InMemoryTtlRefreshTracker>());

        // Complete In-Memory persistence defaults (zero external DB needed for dev / single-host)
        services.TryAddSingleton<InMemoryGameEventStore>();
        services.TryAddSingleton<IGameEventStore>(sp => sp.GetRequiredService<InMemoryGameEventStore>());
        services.TryAddSingleton<InMemoryGameStateStore>();
        services.TryAddSingleton<IGameStateStore>(sp => sp.GetRequiredService<InMemoryGameStateStore>());
        services.TryAddSingleton<InMemoryLobbyStore>();
        services.TryAddSingleton<ILobbyDirectory>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<ILobbyHostStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<ILobbyRoutingStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<IInviteCodeStore>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.TryAddSingleton<InMemoryLobbyPlayerDirectory>();
        services.TryAddSingleton<ILobbyPlayerDirectory>(sp => sp.GetRequiredService<InMemoryLobbyPlayerDirectory>());
        services.TryAddSingleton<InMemoryLobbyGameDirectory>();
        services.TryAddSingleton<ILobbyGameDirectory>(sp => sp.GetRequiredService<InMemoryLobbyGameDirectory>());
        services.TryAddSingleton<InMemoryLobbyBanStore>();
        services.TryAddSingleton<ILobbyBanStore>(sp => sp.GetRequiredService<InMemoryLobbyBanStore>());
        services.TryAddSingleton<InMemoryOwnershipStore>();
        services.TryAddSingleton<IOwnershipStore>(sp => sp.GetRequiredService<InMemoryOwnershipStore>());
        services.TryAddSingleton<InMemoryShardHealthRegistry>();
        services.TryAddSingleton<IShardHealthRegistry>(sp => sp.GetRequiredService<InMemoryShardHealthRegistry>());

        services.TryAddSingleton<IGameStatePublisher, GameStatePublisher>();
        services.TryAddSingleton<IPostActionPublisher, PostActionPublisher>();
        services.TryAddSingleton<IDistributedGameExecutor, DistributedGameExecutor>();
        services.TryAddSingleton<IGameAuthorizationService, GameAuthorizationService>();
        services.TryAddSingleton<IGameTimerExecutor, GameTimerExecutor>();
        services.AddSingletonAs<GameFinalizationService, IGameFinalizationService>();
        services.TryAddSingleton<IGameCompletionOrchestrator, GameCompletionOrchestrator>();

        services.AddSingleton<IPostApplyStep, EventAppendStep>();
        services.AddSingleton<IPostApplyStep, ActiveGameSyncStep>();
        services.AddSingleton<IPostApplyStep, TtlRefreshStep>();
        services.AddSingleton<IPostApplyStep, TimerRescheduleStep>();
        services.AddSingleton<IPostApplyStep, CompletionDetectStep>();

        services.AddSingletonAs<GameActionApplier, IGameActionCore>();
        services.TryAddSingleton<GameCreationValidator>();
        services.TryAddSingleton<GameStateFactory>();
        services.TryAddSingleton<GameRegistrar>();

        services.AddSingleton<IStartGameHandler, StartGameHandler>();
        services.Decorate<IStartGameHandler, StartGameAuthDecorator>();
        services.AddSingleton<ISendActionHandler, SendActionHandler>();
        services.Decorate<ISendActionHandler, SendActionAuthDecorator>();
        services.AddSingleton<IAbortGameHandler, AbortGameHandler>();
        services.Decorate<IAbortGameHandler, AbortGameAuthDecorator>();

        services.TryAddSingleton<LobbyRoleAssigner>();
        services.TryAddSingleton<LateJoinerStateSync>();
        services.TryAddSingleton<ILobbyJoinService, LobbyJoinService>();
        services.TryAddSingleton<ILobbyLeaveService, LobbyLeaveService>();
        services.TryAddSingleton<ILobbyPlayerManagementService, LobbyPlayerManagementService>();
        services.TryAddSingleton<IHostTransferService, HostTransferService>();
        services.TryAddSingleton<IGameCommandService, GameCommandService>();
        services.TryAddSingleton<IGameQueryService, GameQueryService>();

        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryActionRateLimiter>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryTtlRefreshTracker>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<LobbyLockProvider>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryGameEventStore>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryGameStateStore>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryLobbyStore>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryLobbyPlayerDirectory>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryLobbyGameDirectory>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryLobbyBanStore>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryOwnershipStore>());
        services.AddSingleton<IStaleEntryCleanable>(sp => sp.GetRequiredService<InMemoryShardHealthRegistry>());
        services.AddHostedService<StaleEntryCleanupService>();

        return services;
    }

    public static IServiceCollection AddSyncroGame<TRuntime>(this IServiceCollection services, string gameType)
        where TRuntime : class, IGameLifecycle
    {
        services.AddSingleton<IGameLifecycle>(sp =>
        {
            var instance = ActivatorUtilities.CreateInstance<TRuntime>(sp);
            if (!string.Equals(instance.GameType, gameType, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Game runtime {typeof(TRuntime).FullName} reports GameType='{instance.GameType}' " +
                    $"but was registered with gameType='{gameType}'.");
            return instance;
        });
        return services;
    }

    public static IServiceCollection AddSyncroGamesFromAssembly(this IServiceCollection services, Assembly assembly)
        => services.AddSyncroGamesFromAssemblies(assembly);

    public static IServiceCollection AddSyncroGamesFromAssemblies(
        this IServiceCollection services,
        params Assembly[] assemblies)
    {
        var found = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new List<string>();

        foreach (var assembly in assemblies)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t != null).ToArray()!;
            }

            foreach (var type in types)
            {
                if (type.IsAbstract)
                    continue;
                if (!typeof(IGameLifecycle).IsAssignableFrom(type))
                    continue;

                var attr = type.GetCustomAttribute<SyncroGameAttribute>();
                if (attr == null)
                    continue;

                if (!found.TryAdd(attr.GameType, type))
                {
                    duplicates.Add(
                        $"'{attr.GameType}': {found[attr.GameType].FullName} vs {type.FullName}");
                }
            }
        }

        if (duplicates.Count > 0)
            throw new InvalidOperationException(
                $"Duplicate game types found in scanned assemblies:{Environment.NewLine}" +
                string.Join(Environment.NewLine, duplicates));

        foreach (var (_, type) in found)
            services.AddSingleton(typeof(IGameLifecycle), type);

        return services;
    }
}
