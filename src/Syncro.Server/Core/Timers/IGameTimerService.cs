namespace Syncro.Server.Core.Timers;

/// <summary>
/// Manages server-side game timers. Each game can have multiple named timers running simultaneously.
/// </summary>
public interface IGameTimerService
{
    void Schedule(Guid gameId, string timerName, TimeSpan delay, Func<CancellationToken, Task> onExpired);
    bool TryUpdate(Guid gameId, string timerName, TimeSpan delay);
    void Cancel(Guid gameId, string timerName);
    void CancelExcept(Guid gameId, IReadOnlySet<string> activeTimerNames);
    void CancelAll(Guid gameId);
    void TrackLobby(Guid gameId, Guid lobbyId);
    IReadOnlyCollection<Guid> GetActiveLobbyIds();
}
