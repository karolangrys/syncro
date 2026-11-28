using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core.Handlers.Pipeline;

public sealed record PostApplyContext(
    GameState PreviousState,
    GameState NewState,
    IGameLifecycle Runtime,
    IReadOnlyList<GameEvent> Events,
    Guid LobbyId,
    string? ActorPlayerId = null);

public interface IPostApplyStep
{
    int Order { get; }
    Task ExecuteAsync(PostApplyContext context, CancellationToken ct);
}
