namespace Syncro.Contracts;

public sealed record GetServerRequest(
    Guid? LobbyId = null,
    string? InviteCode = null,
    string? UserName = null);
