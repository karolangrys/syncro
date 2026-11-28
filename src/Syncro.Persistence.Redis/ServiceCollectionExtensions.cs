using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Syncro.Persistence.Abstractions;
using Syncro.Persistence.Redis.Stores;

namespace Syncro.Persistence.Redis;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSyncroRedis(this IServiceCollection services)
    {
        services.AddOptions<RedisOptions>()
            .BindConfiguration(RedisOptions.Section)
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RedisOptions>, RedisOptionsValidator>());

        services.TryAddSingleton<IConnectionMultiplexer>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<RedisOptions>>().Value;
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var configOptions = ConfigurationOptions.Parse(opts.ConnectionString);
            configOptions.AbortOnConnectFail = false;
            configOptions.ConnectRetry = 3;
            configOptions.ConnectTimeout = 5000;
            configOptions.SyncTimeout = 5000;
            configOptions.AsyncTimeout = 5000;
            configOptions.ReconnectRetryPolicy = new ExponentialRetry(5000);
            var writer = new RedisTextWriterLogger(loggerFactory.CreateLogger("StackExchange.Redis"));
            return ConnectionMultiplexer.Connect(configOptions, log: writer);
        });

        services.TryAddSingleton<RedisLobbyDirectory>();
        // Use Replace so AddSyncroRedis() overrides InMemory defaults regardless of registration order!
        services.Replace(ServiceDescriptor.Singleton<ILobbyDirectory>(sp => sp.GetRequiredService<RedisLobbyDirectory>()));
        services.Replace(ServiceDescriptor.Singleton<ILobbyHostStore>(sp => sp.GetRequiredService<RedisLobbyDirectory>()));
        services.Replace(ServiceDescriptor.Singleton<ILobbyRoutingStore>(sp => sp.GetRequiredService<RedisLobbyDirectory>()));
        services.Replace(ServiceDescriptor.Singleton<IInviteCodeStore>(sp => sp.GetRequiredService<RedisLobbyDirectory>()));
        services.Replace(ServiceDescriptor.Singleton<IGameStateStore, RedisGameStateStore>());
        services.Replace(ServiceDescriptor.Singleton<IGameEventStore, RedisGameEventStore>());
        services.Replace(ServiceDescriptor.Singleton<ILobbyGameDirectory, RedisLobbyGameDirectory>());
        services.Replace(ServiceDescriptor.Singleton<IOwnershipStore, RedisOwnershipStore>());
        services.Replace(ServiceDescriptor.Singleton<ILobbyPlayerDirectory, RedisLobbyPlayerDirectory>());
        services.Replace(ServiceDescriptor.Singleton<ILobbyBanStore, RedisLobbyBanStore>());
        services.Replace(ServiceDescriptor.Singleton<IShardHealthRegistry, RedisShardHealthRegistry>());

        return services;
    }
}

file sealed class RedisTextWriterLogger : TextWriter
{
    private readonly ILogger _logger;
    public override Encoding Encoding => Encoding.UTF8;

    public RedisTextWriterLogger(ILogger logger) => _logger = logger;

    public override void WriteLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (value.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Exception", StringComparison.OrdinalIgnoreCase))
            _logger.LogError("{RedisLog}", value);
        else if (value.Contains("WARN", StringComparison.OrdinalIgnoreCase))
            _logger.LogWarning("{RedisLog}", value);
        else
            _logger.LogDebug("{RedisLog}", value);
    }

    public override void Write(string? value) => WriteLine(value);
}
