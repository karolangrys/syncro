namespace Syncro.Contracts;

public sealed record LobbyPlayersUpdated(Guid LobbyId, IReadOnlyList<LobbyPlayer> Players);
