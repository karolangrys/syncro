using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;

namespace Syncro.Server.Core.Handlers.Pipeline;

internal sealed class EventAppendStep : IPostApplyStep
{
    private readonly IGameEventStore _gameEventStore;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;

    public EventAppendStep(IGameEventStore gameEventStore, IOptionsMonitor<SyncroOptions> options)
    {
        _gameEventStore = gameEventStore;
        _optionsMonitor = options;
    }

    public int Order => 10;

    public async Task ExecuteAsync(PostApplyContext context, CancellationToken ct)
    {
        if (context.Events.Count == 0) return;
        await _gameEventStore.AppendEventsAsync(
            context.NewState.GameId, context.NewState.Revision, context.Events,
            _optionsMonitor.CurrentValue.LobbyTtl, ct).ConfigureAwait(false);
    }
}
