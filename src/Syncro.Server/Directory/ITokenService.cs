namespace Syncro.AspNetCore.Directory;

public interface ITokenService
{
    (string Token, DateTimeOffset ExpiresUtc) CreateToken(string playerId, Guid lobbyId, string serverId, string? userName = null);
}
