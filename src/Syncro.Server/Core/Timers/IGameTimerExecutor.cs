using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core.Timers;

public interface IGameTimerExecutor
{
    void ScheduleIfNeeded(IGameLifecycle runtime, GameState state, Guid lobbyId);
    void CancelAll(Guid gameId);
}
