namespace Syncro.Contracts;

public sealed record LobbyGameInfo(Guid GameId, string GameType, SyncroGameStatus Status, DateTimeOffset StartedAt);
