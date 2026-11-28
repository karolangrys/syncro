using Syncro.Contracts;

namespace Syncro.Persistence.Abstractions;

public interface IGameEventStore
{
    Task AppendEventsAsync(Guid gameId, long revision, IReadOnlyList<GameEvent> events, TimeSpan? ttl = null, CancellationToken ct = default);
    Task<IReadOnlyList<GameEventRecord>> GetEventsAsync(Guid gameId, long fromRevision, CancellationToken ct = default);
    Task DeleteEventsAsync(Guid gameId, CancellationToken ct = default);
}
