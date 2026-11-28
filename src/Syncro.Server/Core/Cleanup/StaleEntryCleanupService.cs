using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Server.Abstractions;

namespace Syncro.Server.Core.Cleanup;

internal sealed class StaleEntryCleanupService : IHostedService, IDisposable
{
    private readonly IStaleEntryCleanable[] _cleanables;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<StaleEntryCleanupService> _logger;
    private Timer? _timer;

    public StaleEntryCleanupService(
        IEnumerable<IStaleEntryCleanable> cleanables,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<StaleEntryCleanupService> logger)
    {
        _cleanables = cleanables.ToArray();
        _optionsMonitor = options;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var interval = _optionsMonitor.CurrentValue.StaleEntryCleanupInterval;
        _timer = new Timer(Cleanup, null, interval, interval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    private void Cleanup(object? state)
    {
        var maxAge = _optionsMonitor.CurrentValue.LobbyTtl * 2;
        var totalRemoved = 0;
        foreach (var cleanable in _cleanables)
        {
            try
            {
                totalRemoved += cleanable.RemoveStaleEntries(maxAge);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during stale entry cleanup in {Type}", cleanable.GetType().Name);
            }
        }
        if (totalRemoved > 0)
            _logger.LogInformation("Stale entry cleanup removed {Count} entries", totalRemoved);
    }

    public void Dispose() => _timer?.Dispose();
}
