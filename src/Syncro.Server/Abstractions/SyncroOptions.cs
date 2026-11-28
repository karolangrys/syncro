using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Syncro.Server.Abstractions;

public sealed class SyncroOptions
{
    /// <summary>
    /// Configuration section name. A single game-server instance is a "Shard" in Syncro's topology.
    /// </summary>
    public const string Section = "Shard";

    /// <summary>
    /// Unique identifier for this instance (also used as the expected JWT audience by default).
    /// Defaults to <see cref="Environment.MachineName"/>.
    /// </summary>
    public string InstanceId { get; set; } = GetDefaultInstanceId();

    private static string GetDefaultInstanceId()
    {
        try { return Environment.MachineName; }
        catch { return Guid.NewGuid().ToString(); }
    }

    public TimeSpan OwnershipTtl { get; set; } = TimeSpan.FromSeconds(60);
    public TimeSpan GameStateTtl { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Maximum number of actions a player may send per second. Set to <c>0</c> to disable rate limiting.
    /// </summary>
    public int ActionRateLimitPerSecond { get; set; } = 5;

    /// <summary>Maximum allowed size in bytes for a single action payload.</summary>
    public int MaxActionPayloadBytes { get; set; } = 1024;

    public TimeSpan GameRuntimeTimeout { get; set; } = TimeSpan.FromMilliseconds(5000);

    /// <summary>
    /// Minimum interval between lobby TTL refreshes during active gameplay.
    /// </summary>
    public TimeSpan TtlRefreshInterval { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan LobbyTtl { get; set; } = Syncro.Contracts.SyncroDefaults.LobbyTtl;

    public TimeSpan LobbyLockTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public int DefaultRetryAfterMs { get; set; } = 1000;

    public TimeSpan StaleEntryCleanupInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How frequently this shard reports its liveness heartbeat and renews active lobby leases.
    /// </summary>
    public TimeSpan ShardHeartbeatInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long a shard's heartbeat stays valid before Directory considers the shard offline for failover.
    /// Must be at least 2× <see cref="ShardHeartbeatInterval"/>.
    /// </summary>
    public TimeSpan ShardHeartbeatTtl { get; set; } = TimeSpan.FromSeconds(15);
}

public sealed class SyncroOptionsValidator : IValidateOptions<SyncroOptions>
{
    private readonly ILogger<SyncroOptionsValidator>? _logger;

    public SyncroOptionsValidator() { }

    public SyncroOptionsValidator(ILogger<SyncroOptionsValidator> logger)
    {
        _logger = logger;
    }

    public ValidateOptionsResult Validate(string? name, SyncroOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.InstanceId))
            return ValidateOptionsResult.Fail("InstanceId must not be empty");
        if (options.GameRuntimeTimeout <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("GameRuntimeTimeout must be greater than zero");
        if (options.OwnershipTtl <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("OwnershipTtl must be greater than zero");
        if (options.ActionRateLimitPerSecond < 0)
            return ValidateOptionsResult.Fail("ActionRateLimitPerSecond must be 0 (disabled) or greater");
        if (options.MaxActionPayloadBytes <= 0)
            return ValidateOptionsResult.Fail("MaxActionPayloadBytes must be greater than 0");
        if (options.TtlRefreshInterval <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("TtlRefreshInterval must be greater than zero");
        if (options.GameStateTtl <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("GameStateTtl must be greater than zero");
        if (options.LobbyTtl <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("LobbyTtl must be greater than zero");
        if (options.LobbyLockTimeout <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("LobbyLockTimeout must be greater than zero");
        if (options.DefaultRetryAfterMs <= 0)
            return ValidateOptionsResult.Fail("DefaultRetryAfterMs must be greater than zero");
        if (options.StaleEntryCleanupInterval <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("StaleEntryCleanupInterval must be greater than zero");
        if (options.ShardHeartbeatInterval <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("ShardHeartbeatInterval must be greater than zero");
        if (options.ShardHeartbeatTtl < options.ShardHeartbeatInterval * 2)
            return ValidateOptionsResult.Fail("ShardHeartbeatTtl must be at least 2× ShardHeartbeatInterval");
        if (options.OwnershipTtl < options.GameRuntimeTimeout * 3)
            return ValidateOptionsResult.Fail(
                "OwnershipTtl must be at least 3× GameRuntimeTimeout to prevent ownership expiry during action execution.");

        if (options.LobbyTtl != Syncro.Contracts.SyncroDefaults.LobbyTtl)
        {
            _logger?.LogWarning(
                "Shard:LobbyTtl ({LobbyTtl}) differs from SyncroDefaults.LobbyTtl ({DefaultTtl}). " +
                "Ensure this matches Directory:LobbyTtl on the Directory service to avoid lobby expiration drift",
                options.LobbyTtl, Syncro.Contracts.SyncroDefaults.LobbyTtl);
        }

        return ValidateOptionsResult.Success;
    }
}
