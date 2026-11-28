using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Syncro.Contracts;

namespace Syncro.AspNetCore.Directory;

internal sealed class TokenService : ITokenService
{
    private static readonly JsonWebTokenHandler TokenHandler = new();

    private readonly JwtOptions _options;
    private readonly SigningCredentials _credentials;

    public TokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public (string Token, DateTimeOffset ExpiresUtc) CreateToken(string playerId, Guid lobbyId, string serverId, string? userName = null)
    {
        var expires = DateTimeOffset.UtcNow.AddSeconds(_options.TokenTtlSeconds);

        var claims = new Dictionary<string, object>
        {
            [SyncroClaimTypes.PlayerId] = playerId,
            [SyncroClaimTypes.LobbyId] = lobbyId.ToString(),
        };

        if (!string.IsNullOrWhiteSpace(userName))
            claims[SyncroClaimTypes.UserName] = userName;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = serverId,
            Expires = expires.UtcDateTime,
            SigningCredentials = _credentials,
            Claims = claims,
        };

        var token = TokenHandler.CreateToken(descriptor);
        return (token, expires);
    }
}
