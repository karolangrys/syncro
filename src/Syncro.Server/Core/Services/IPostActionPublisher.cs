using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Services;

/// <summary>
/// Publishes the result of a game action (state updates, events, game-finished signal).
/// Used by <see cref="SendActionHandler"/> and <see cref="GameTimerExecutor"/> after
/// <see cref="IGameActionCore.ApplyCoreAsync"/> returns successfully.
/// </summary>
internal interface IPostActionPublisher
{
    Task PublishResultAsync(Guid lobbyId, ApplyCoreResult result, CancellationToken ct);
}
