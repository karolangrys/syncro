namespace Syncro.Contracts;

public sealed record GameAborted(Guid LobbyId, Guid GameId, string AbortedByPlayerId);
