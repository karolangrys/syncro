using Microsoft.AspNetCore.Http;

namespace Syncro.AspNetCore.Directory;

public sealed class DirectoryOptions
{
    public const string Section = "Directory";
    public List<ShardServerConfig> ShardServers { get; set; } = new();

    /// <summary>
    /// When <c>true</c> and <see cref="ShardServers"/> is empty (e.g. via <c>AddSyncroServer()</c>),
    /// Directory routes lobbies to the current ASP.NET Core host using the incoming request's scheme and host.
    /// </summary>
    public bool AllowSelfHostedShard { get; set; }

    public TimeSpan LobbyTtl { get; set; } = Syncro.Contracts.SyncroDefaults.LobbyTtl;

    /// <summary>
    /// SameSite mode for guest identity cookies. Defaults to <see cref="SameSiteMode.Lax"/>.
    /// Set to <see cref="SameSiteMode.None"/> (with HTTPS) when frontend and Directory are on different domains.
    /// </summary>
    public SameSiteMode GuestCookieSameSite { get; set; } = SameSiteMode.Lax;

    /// <summary>
    /// Secure policy for guest identity cookies. Defaults to <see cref="CookieSecurePolicy.SameAsRequest"/>
    /// so HTTPS deployments set <c>Secure</c> automatically while HTTP LAN development continues to work.
    /// </summary>
    public CookieSecurePolicy GuestCookieSecurePolicy { get; set; } = CookieSecurePolicy.SameAsRequest;
}
