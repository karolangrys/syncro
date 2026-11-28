using Microsoft.Extensions.Logging.Abstractions;
using Syncro.Server;
using Syncro.Server.Core.Timers;

namespace Syncro.Tests.Core;

public class GameTimerServiceTests
{
    [Fact]
    public void Schedule_AndCancel_ShouldNotThrow()
    {
        var logger = NullLogger<GameTimerService>.Instance;
        using var service = new GameTimerService(logger);

        var gameId = Guid.NewGuid();
        var tcs = new TaskCompletionSource<bool>();

        service.Schedule(gameId, "test", TimeSpan.FromMilliseconds(500), _ =>
        {
            tcs.SetResult(true);
            return Task.CompletedTask;
        });

        service.Cancel(gameId, "test");
        
        Assert.False(tcs.Task.IsCompleted);
    }

    [Fact]
    public async Task Schedule_ShouldTriggerCallback()
    {
        var logger = NullLogger<GameTimerService>.Instance;
        using var service = new GameTimerService(logger);

        var gameId = Guid.NewGuid();
        var tcs = new TaskCompletionSource<bool>();

        service.Schedule(gameId, "test", TimeSpan.FromMilliseconds(50), _ =>
        {
            tcs.SetResult(true);
            return Task.CompletedTask;
        });

        var result = await Task.WhenAny(tcs.Task, Task.Delay(500));
        Assert.Equal(tcs.Task, result);
    }

    [Fact]
    public async Task Multithreaded_ScheduleAndCancel_ShouldNotCrash()
    {
        var logger = NullLogger<GameTimerService>.Instance;
        using var service = new GameTimerService(logger);
        var gameId = Guid.NewGuid();

        var tasks = new List<Task>();
        for (var i = 0; i < 100; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                service.Schedule(gameId, "test", TimeSpan.FromMilliseconds(100), _ => Task.CompletedTask);
            }));
            tasks.Add(Task.Run(() =>
            {
                service.Cancel(gameId, "test");
            }));
        }

        await Task.WhenAll(tasks);
        Assert.True(true);
    }
}
