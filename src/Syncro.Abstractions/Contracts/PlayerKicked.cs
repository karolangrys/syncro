namespace Syncro.Contracts;

public sealed record PlayerKicked(Guid LobbyId, string KickedBy, string KickedPlayerId);
