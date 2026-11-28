using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;

namespace Syncro.AspNetCore.Directory;

internal sealed class ShardSelector : IShardSelector
{
    private int _index = -1;
    private readonly IOptionsMonitor<DirectoryOptions> _directoryOptions;
    private readonly IOptionsMonitor<SyncroOptions> _syncroOptions;
    private readonly IShardHealthRegistry _shardHealth;

    public ShardSelector(
        IOptionsMonitor<DirectoryOptions> directoryOptions,
        IOptionsMonitor<SyncroOptions> syncroOptions,
        IShardHealthRegistry shardHealth)
    {
        _directoryOptions = directoryOptions;
        _syncroOptions = syncroOptions;
        _shardHealth = shardHealth;
    }

    public async Task<ShardServerConfig?> SelectShardAsync(
        HttpContext? httpContext = null,
        string? excludeShardId = null,
        CancellationToken ct = default)
    {
        var dirOpts = _directoryOptions.CurrentValue;
        var servers = dirOpts.ShardServers;

        if (servers.Count == 0)
        {
            if (dirOpts.AllowSelfHostedShard && httpContext is not null)
            {
                var selfId = _syncroOptions.CurrentValue.InstanceId;
                if (string.Equals(selfId, excludeShardId, StringComparison.Ordinal))
                    return null;

                var baseUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
                return new ShardServerConfig { Id = selfId, BaseUrl = baseUrl };
            }
            return null;
        }

        var candidateIds = servers
            .Where(s => !string.Equals(s.Id, excludeShardId, StringComparison.Ordinal))
            .Select(s => s.Id)
            .ToArray();

        if (candidateIds.Length == 0)
            return null;

        var healthyIds = await _shardHealth.GetHealthyShardsAsync(candidateIds, ct).ConfigureAwait(false);
        var eligible = servers
            .Where(s => healthyIds.Contains(s.Id) && !string.Equals(s.Id, excludeShardId, StringComparison.Ordinal))
            .ToList();

        if (eligible.Count == 0)
            return null;

        var idx = (int)((uint)Interlocked.Increment(ref _index) % (uint)eligible.Count);
        return eligible[idx];
    }
}
