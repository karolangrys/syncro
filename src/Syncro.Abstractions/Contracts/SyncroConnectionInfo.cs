namespace Syncro.Contracts;

public sealed record SyncroConnectionInfo(
    string ServerBaseUrl,
    string ConnectionToken,
    Guid LobbyId,
    DateTimeOffset ExpiresUtc,
    string PlayerId,
    bool IsGuest);
