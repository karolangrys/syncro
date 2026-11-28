using System.Text.Json;
using Syncro.Contracts;
using Syncro.Server;
using Syncro.Server.Core.InMemory;

namespace Syncro.Tests.Core;

public class InMemoryGameEventStoreTests
{
    private readonly InMemoryGameEventStore _store = new();
    private readonly Guid _gameId = Guid.NewGuid();

    [Fact]
    public async Task AppendAndGetEvents_ShouldWorkCorrectly()
    {
        var e1 = new GameEvent("Ev1", JsonSerializer.SerializeToElement(new { }));
        var e2 = new GameEvent("Ev2", JsonSerializer.SerializeToElement(new { }));

        await _store.AppendEventsAsync(_gameId, 1, new[] { e1 });
        await _store.AppendEventsAsync(_gameId, 2, new[] { e2 });

        var records = await _store.GetEventsAsync(_gameId, 0);

        Assert.Equal(2, records.Count);
        Assert.Equal(1, records[0].Revision);
        Assert.Single(records[0].Events);
        Assert.Equal("Ev1", records[0].Events[0].EventType);

        Assert.Equal(2, records[1].Revision);
        Assert.Single(records[1].Events);
        Assert.Equal("Ev2", records[1].Events[0].EventType);
    }

    [Fact]
    public async Task GetEvents_WithFromRevision_ShouldFilterProperly()
    {
        await _store.AppendEventsAsync(_gameId, 10, new[] { new GameEvent("Ev1", default) });
        await _store.AppendEventsAsync(_gameId, 20, new[] { new GameEvent("Ev2", default) });
        await _store.AppendEventsAsync(_gameId, 30, new[] { new GameEvent("Ev3", default) });

        var records = await _store.GetEventsAsync(_gameId, 20);

        Assert.Equal(2, records.Count);
        Assert.Equal(20, records[0].Revision);
        Assert.Equal(30, records[1].Revision);
    }

    [Fact]
    public async Task AppendEvents_Multithreaded_ShouldNotLoseData()
    {
        var tasks = new List<Task>();
        for (int i = 0; i < 100; i++)
        {
            var rev = i;
            tasks.Add(Task.Run(async () =>
            {
                var ev = new GameEvent($"Ev{rev}", default);
                await _store.AppendEventsAsync(_gameId, rev, new[] { ev });
            }));
        }

        await Task.WhenAll(tasks);

        var records = await _store.GetEventsAsync(_gameId, 0);
        Assert.Equal(100, records.Count);
    }
}
