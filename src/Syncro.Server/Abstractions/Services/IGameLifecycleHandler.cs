namespace Syncro.Server.Abstractions.Services;

/// <summary>
/// Handles game lifecycle events (finished / aborted).
/// Register additional implementations via DI to extend behavior without modifying core services.
/// </summary>
public interface IGameLifecycleHandler
{
    Task OnGameFinishedAsync(Guid lobbyId, Guid gameId, CancellationToken ct = default);
    Task OnGameAbortedAsync(Guid lobbyId, Guid gameId, string abortedByPlayerId, CancellationToken ct = default);
}
