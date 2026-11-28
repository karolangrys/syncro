namespace Syncro.Contracts;

public sealed record GameEventRecord(long Revision, IReadOnlyList<GameEvent> Events);
