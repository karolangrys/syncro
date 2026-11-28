using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Handlers.Pipeline;

internal sealed class TimerRescheduleStep : IPostApplyStep
{
    private readonly IGameTimerExecutor _timerExecutor;

    public TimerRescheduleStep(IGameTimerExecutor timerExecutor)
    {
        _timerExecutor = timerExecutor;
    }

    public int Order => 40;

    public Task ExecuteAsync(PostApplyContext context, CancellationToken ct)
    {
        _timerExecutor.ScheduleIfNeeded(context.Runtime, context.NewState, context.LobbyId);
        return Task.CompletedTask;
    }
}
