namespace Syncro.Persistence.Abstractions;

/// <summary>
/// Lobby lifecycle operations: creating a lobby and refreshing its TTL.
/// For host/routing/invite lookups inject the narrower <see cref="ILobbyHostStore"/>,
/// <see cref="ILobbyRoutingStore"/>, or <see cref="IInviteCodeStore"/> interfaces directly.
/// </summary>
public interface ILobbyDirectory
{
    Task CreateLobbyAsync(Guid lobbyId, string hostPlayerId, string serverId, string serverBaseUrl, string inviteCode, TimeSpan ttl, CancellationToken ct = default);
    Task RefreshTtlAsync(Guid lobbyId, TimeSpan ttl, CancellationToken ct = default);
}
