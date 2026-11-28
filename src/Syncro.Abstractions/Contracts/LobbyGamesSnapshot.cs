namespace Syncro.Contracts;

public sealed record LobbyGamesSnapshot(
    Guid LobbyId,
    ActiveLobbyGame? ActiveGame,
    IReadOnlyList<LobbyGameInfo> Games);
