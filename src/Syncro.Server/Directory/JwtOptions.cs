namespace Syncro.AspNetCore.Directory;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    /// <summary>
    /// HMAC-SHA256 signing key. Must be at least 32 characters.
    /// Never store in appsettings.json. Configure via:
    ///   - Development: dotnet user-secrets set "Jwt:Key" "your-secret-key"
    ///   - Production:  environment variable Jwt__Key (double underscore = nested key)
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// JWT issuer claim (<c>iss</c>). Must match the value validated by the game server.
    /// </summary>
    public string Issuer { get; set; } = "syncro";

    /// <summary>
    /// JWT lifetime in seconds. Default 900s (15 min).
    /// This token is used only for the initial SignalR connection handshake.
    /// The hub manages its own session lifecycle independently of token expiry.
    /// Clients should refresh the token via the Directory API before it expires
    /// to allow uninterrupted reconnections.
    /// </summary>
    public int TokenTtlSeconds { get; set; } = 900;
}
