namespace Syncro.Contracts;

public sealed record DirectoryServerResponse(SyncroConnectionInfo Connection, string? InviteCode = null);
