using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.AspNetCore.SignalR;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Cleanup;

/// <summary>
/// Periodically publishes this shard's liveness heartbeat and renews distributed ownership locks
/// for lobbies that have active connections or scheduled server-side timers on this shard.
/// </summary>
internal sealed class ShardHeartbeatService : BackgroundService
{
    private readonly IShardHealthRegistry _shardHealth;
    private readonly IOwnershipStore _ownershipStore;
    private readonly IConnectionLobbyTracker _connectionTracker;
    private readonly IGameTimerService _timerService;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<ShardHeartbeatService> _logger;

    public ShardHeartbeatService(
        IShardHealthRegistry shardHealth,
        IOwnershipStore ownershipStore,
        IConnectionLobbyTracker connectionTracker,
        IGameTimerService timerService,
        IOptionsMonitor<SyncroOptions> optionsMonitor,
        ILogger<ShardHeartbeatService> logger)
    {
        _shardHealth = shardHealth;
        _ownershipStore = ownershipStore;
        _connectionTracker = connectionTracker;
        _timerService = timerService;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await PulseAsync(cancellationToken).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var interval = _optionsMonitor.CurrentValue.ShardHeartbeatInterval;
            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
                await PulseAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error during shard heartbeat pulse");
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var instanceId = _optionsMonitor.CurrentValue.InstanceId;
            await _shardHealth.RemoveHeartbeatAsync(instanceId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to remove shard heartbeat during shutdown");
        }
    }

    private async Task PulseAsync(CancellationToken ct)
    {
        var opts = _optionsMonitor.CurrentValue;
        await _shardHealth.ReportHeartbeatAsync(opts.InstanceId, opts.ShardHeartbeatTtl, ct).ConfigureAwait(false);

        var activeLobbies = new HashSet<Guid>(_connectionTracker.GetActiveLobbies());
        foreach (var timerLobbyId in _timerService.GetActiveLobbyIds())
            activeLobbies.Add(timerLobbyId);

        foreach (var lobbyId in activeLobbies)
        {
            if (await _ownershipStore.IsOwnerAsync(lobbyId, opts.InstanceId, ct).ConfigureAwait(false))
            {
                await _ownershipStore.TryAcquireAsync(lobbyId, opts.InstanceId, opts.OwnershipTtl, ct).ConfigureAwait(false);
            }
        }
    }
}
