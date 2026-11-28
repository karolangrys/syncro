namespace Syncro.Contracts;

public sealed record StartGameRequest(Guid LobbyId, string GameType, string? Config = null);
