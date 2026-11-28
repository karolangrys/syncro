using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.Handlers.Pipeline;

internal sealed class TtlRefreshStep : IPostApplyStep
{
    private readonly ITtlRefreshTracker _ttlRefreshTracker;
    private readonly ILobbyDirectory _lobbyDirectory;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;

    public TtlRefreshStep(
        ITtlRefreshTracker ttlRefreshTracker,
        ILobbyDirectory lobbyDirectory,
        IOptionsMonitor<SyncroOptions> options)
    {
        _ttlRefreshTracker = ttlRefreshTracker;
        _lobbyDirectory = lobbyDirectory;
        _optionsMonitor = options;
    }

    public int Order => 30;

    public async Task ExecuteAsync(PostApplyContext context, CancellationToken ct)
    {
        var opts = _optionsMonitor.CurrentValue;
        if (!_ttlRefreshTracker.ShouldRefreshAndMark(context.LobbyId, opts.TtlRefreshInterval)) return;
        await _lobbyDirectory.RefreshTtlAsync(context.LobbyId, opts.LobbyTtl, ct).ConfigureAwait(false);
    }
}
