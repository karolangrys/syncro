namespace Syncro.Contracts;

public sealed record GameInProgress(Guid LobbyId, Guid GameId, string GameType);
