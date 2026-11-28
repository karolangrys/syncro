using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Abstractions.Services;

public interface IGameStatePublisher
{
    Task PublishStateAsync(Guid lobbyId, IGameLifecycle runtime, GameState state, IReadOnlyList<string>? affectedPlayers = null, CancellationToken ct = default);
}
