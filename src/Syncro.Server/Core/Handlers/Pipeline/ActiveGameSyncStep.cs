using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;

namespace Syncro.Server.Core.Handlers.Pipeline;

internal sealed class ActiveGameSyncStep : IPostApplyStep
{
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;

    public ActiveGameSyncStep(ILobbyGameDirectory gameDirectory, IOptionsMonitor<SyncroOptions> options)
    {
        _gameDirectory = gameDirectory;
        _optionsMonitor = options;
    }

    public int Order => 20;

    public async Task ExecuteAsync(PostApplyContext context, CancellationToken ct)
    {
        if (context.NewState.Status != SyncroGameStatus.Running && context.NewState.Status != SyncroGameStatus.Paused)
            return;

        var existingSnapshot = await _gameDirectory.GetSnapshotAsync(context.LobbyId, ct).ConfigureAwait(false);
        var participantIds = existingSnapshot?.ActiveGame?.GameId == context.PreviousState.GameId
            ? existingSnapshot.ActiveGame.PlayerIds
            : null;

        var updatedActive = new ActiveLobbyGame(
            context.PreviousState.GameId,
            context.PreviousState.GameType,
            context.NewState.Status,
            context.NewState.Revision,
            participantIds);
        await _gameDirectory.SetActiveGameAsync(context.LobbyId, updatedActive, _optionsMonitor.CurrentValue.LobbyTtl, ct).ConfigureAwait(false);
    }
}
