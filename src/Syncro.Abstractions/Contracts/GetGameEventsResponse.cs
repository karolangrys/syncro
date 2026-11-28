namespace Syncro.Contracts;

public sealed record GetGameEventsResponse(
    Guid GameId,
    IReadOnlyList<GameEventRecord> Records);
