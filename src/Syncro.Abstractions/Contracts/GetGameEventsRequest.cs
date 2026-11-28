namespace Syncro.Contracts;

public sealed record GetGameEventsRequest(
    Guid LobbyId,
    Guid GameId,
    long FromRevision);
