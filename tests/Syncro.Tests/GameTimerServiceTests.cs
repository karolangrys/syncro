using Microsoft.Extensions.Logging.Abstractions;
using Syncro.Server;
using Syncro.Server.Core.Timers;

namespace Syncro.Tests;

public class GameTimerServiceTests
{
    private const string TimerName = "test_timer";

    [Fact]
    public async Task Schedule_FiresCallback_AfterDelay()
    {
        using var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var gameId = Guid.NewGuid();
        var fired = false;

        svc.Schedule(gameId, TimerName, TimeSpan.FromMilliseconds(50), _ =>
        {
            fired = true;
            return Task.CompletedTask;
        });

        await Task.Delay(200);
        Assert.True(fired);
    }

    [Fact]
    public async Task Schedule_ReplacesExistingTimer_OldCallbackNotFired()
    {
        using var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var gameId = Guid.NewGuid();
        var firstFired = false;
        var secondFired = false;

        svc.Schedule(gameId, TimerName, TimeSpan.FromMilliseconds(80), _ =>
        {
            firstFired = true;
            return Task.CompletedTask;
        });

        // Immediately reschedule — first timer should be cancelled
        svc.Schedule(gameId, TimerName, TimeSpan.FromMilliseconds(50), _ =>
        {
            secondFired = true;
            return Task.CompletedTask;
        });

        await Task.Delay(200);
        Assert.False(firstFired);
        Assert.True(secondFired);
    }

    [Fact]
    public async Task Schedule_MultipleNamedTimers_FireIndependently()
    {
        using var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var gameId = Guid.NewGuid();
        var timer1Fired = false;
        var timer2Fired = false;

        svc.Schedule(gameId, "timer1", TimeSpan.FromMilliseconds(50), _ =>
        {
            timer1Fired = true;
            return Task.CompletedTask;
        });
        svc.Schedule(gameId, "timer2", TimeSpan.FromMilliseconds(80), _ =>
        {
            timer2Fired = true;
            return Task.CompletedTask;
        });

        await Task.Delay(200);
        Assert.True(timer1Fired);
        Assert.True(timer2Fired);
    }

    [Fact]
    public async Task Cancel_SpecificTimer_OtherTimerStillFires()
    {
        using var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var gameId = Guid.NewGuid();
        var timer1Fired = false;
        var timer2Fired = false;

        svc.Schedule(gameId, "timer1", TimeSpan.FromMilliseconds(50), _ =>
        {
            timer1Fired = true;
            return Task.CompletedTask;
        });
        svc.Schedule(gameId, "timer2", TimeSpan.FromMilliseconds(50), _ =>
        {
            timer2Fired = true;
            return Task.CompletedTask;
        });

        svc.Cancel(gameId, "timer1");
        await Task.Delay(200);

        Assert.False(timer1Fired);
        Assert.True(timer2Fired);
    }

    [Fact]
    public async Task CancelAll_PreventsAllCallbacksFromFiring()
    {
        using var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var gameId = Guid.NewGuid();
        var fired = false;

        svc.Schedule(gameId, TimerName, TimeSpan.FromMilliseconds(80), _ =>
        {
            fired = true;
            return Task.CompletedTask;
        });

        svc.CancelAll(gameId);
        await Task.Delay(200);

        Assert.False(fired);
    }

    [Fact]
    public async Task Dispose_CancelsAllActiveTimers()
    {
        var svc = new GameTimerService(NullLogger<GameTimerService>.Instance);
        var game1 = Guid.NewGuid();
        var game2 = Guid.NewGuid();
        var fired1 = false;
        var fired2 = false;

        svc.Schedule(game1, "t1", TimeSpan.FromMilliseconds(80), _ => { fired1 = true; return Task.CompletedTask; });
        svc.Schedule(game2, "t2", TimeSpan.FromMilliseconds(80), _ => { fired2 = true; return Task.CompletedTask; });

        svc.Dispose();
        await Task.Delay(200);

        Assert.False(fired1);
        Assert.False(fired2);
    }
}
