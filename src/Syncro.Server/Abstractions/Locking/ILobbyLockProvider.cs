namespace Syncro.Server.Abstractions.Locking;

/// <summary>
/// Manages per-lobby semaphores for local mutual exclusion.
/// <para>
/// Use this directly when the operation is always performed by the owning instance
/// (e.g. host transfer, disconnect handling) — no distributed ownership check is needed.
/// </para>
/// <para>
/// Use <see cref="IDistributedGameExecutor"/> instead when operating on game state,
/// as it combines this semaphore with a Redis ownership check to prevent
/// concurrent mutations across multiple server instances.
/// </para>
/// </summary>
public interface ILobbyLockProvider
{
    SemaphoreSlim GetLock(Guid lobbyId);
    void Release(Guid lobbyId);
}
