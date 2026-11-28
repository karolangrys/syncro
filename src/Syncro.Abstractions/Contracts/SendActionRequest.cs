namespace Syncro.Contracts;

public sealed record SendActionRequest(Guid LobbyId, Guid GameId, string ActionType, string? Payload = null, long? ExpectedRevision = null);
