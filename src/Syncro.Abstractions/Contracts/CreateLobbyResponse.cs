namespace Syncro.Contracts;

public sealed record CreateLobbyResponse(SyncroConnectionInfo Connection, string InviteCode);
