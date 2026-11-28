namespace Syncro.Persistence.Abstractions;

public interface ILobbyRoutingStore
{
    Task<string?> GetServerBaseUrlAsync(Guid lobbyId, CancellationToken ct = default);
    Task<string?> GetServerIdAsync(Guid lobbyId, CancellationToken ct = default);
    Task<(string? BaseUrl, string? ServerId)> GetLobbyServerInfoAsync(Guid lobbyId, CancellationToken ct = default);
    Task UpdateLobbyServerAsync(Guid lobbyId, string serverId, string serverBaseUrl, TimeSpan ttl, CancellationToken ct = default);
}
