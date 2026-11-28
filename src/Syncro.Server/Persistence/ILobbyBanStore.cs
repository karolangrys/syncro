namespace Syncro.Persistence.Abstractions;

public interface ILobbyBanStore
{
    Task BanPlayerAsync(Guid lobbyId, string playerId, TimeSpan ttl, CancellationToken ct = default);
    Task<bool> IsPlayerBannedAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
}
