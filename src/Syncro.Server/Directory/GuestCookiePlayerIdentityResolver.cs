using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Syncro.Contracts;

namespace Syncro.AspNetCore.Directory;

internal sealed class GuestCookiePlayerIdentityResolver : IPlayerIdentityResolver
{
    private const string GuestIdCookieName = "syncro_guest_id";
    private const string GuestNameCookieName = "syncro_guest_name";
    private const string PreferredUsernameClaim = "preferred_username";
    private const int MaxUserNameLength = 32;

    private readonly IOptionsMonitor<DirectoryOptions> _optionsMonitor;
    private readonly ILogger<GuestCookiePlayerIdentityResolver> _logger;

    public GuestCookiePlayerIdentityResolver(
        IOptionsMonitor<DirectoryOptions> optionsMonitor,
        ILogger<GuestCookiePlayerIdentityResolver> logger)
    {
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    public (string PlayerId, bool IsGuest, string? UserName, IResult? ValidationError) Resolve(HttpContext http, string? requestUserName)
    {
        // Reject explicit whitespace-only input, while allowing null / empty string to fall back to stored/generated name
        if (requestUserName is { Length: > 0 } && string.IsNullOrWhiteSpace(requestUserName))
            return (string.Empty, false, null, Results.BadRequest("UserName cannot be whitespace"));

        var trimmedRequestName = string.IsNullOrWhiteSpace(requestUserName) ? null : requestUserName.Trim();
        if (trimmedRequestName is { Length: > MaxUserNameLength })
            return (string.Empty, false, null, Results.BadRequest($"UserName must be {MaxUserNameLength} characters or fewer"));

        var (playerId, isGuest, fallbackName) = ResolvePlayer(http);
        if (string.IsNullOrEmpty(playerId))
            return (string.Empty, false, null, Results.Unauthorized());

        var resolvedName = trimmedRequestName ?? fallbackName;
        if (string.IsNullOrWhiteSpace(resolvedName))
        {
            var shortSuffix = playerId.Length >= 4 ? playerId[..4].ToUpperInvariant() : playerId.ToUpperInvariant();
            resolvedName = $"Guest-{shortSuffix}";
        }
        else if (resolvedName.Length > MaxUserNameLength)
        {
            resolvedName = resolvedName[..MaxUserNameLength];
        }

        if (isGuest && trimmedRequestName is not null)
        {
            http.Response.Cookies.Append(
                GuestNameCookieName,
                Uri.EscapeDataString(trimmedRequestName),
                BuildCookieOptions(http));
        }

        return (playerId, isGuest, resolvedName, null);
    }

    private (string PlayerId, bool IsGuest, string? FallbackUserName) ResolvePlayer(HttpContext http)
    {
        // Ignore Syncro's own short-lived lobby tokens (identified by the lobbyId claim) if a single-host
        // consumer happened to configure JwtBearer as the default scheme.
        if (http.User.Identity?.IsAuthenticated == true &&
            !http.User.HasClaim(c => c.Type == SyncroClaimTypes.LobbyId))
        {
            var id = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? http.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                     ?? http.User.Identity.Name;

            if (string.IsNullOrWhiteSpace(id))
            {
                _logger.LogWarning("Authenticated user has no NameIdentifier, sub, or Name claim");
                return (string.Empty, false, null);
            }

            var claimName = http.User.FindFirst(ClaimTypes.Name)?.Value
                            ?? http.User.FindFirst(JwtRegisteredClaimNames.Name)?.Value
                            ?? http.User.FindFirst(PreferredUsernameClaim)?.Value
                            ?? http.User.Identity.Name;

            return (id, false, claimName?.Trim());
        }

        if (!http.Request.Cookies.TryGetValue(GuestIdCookieName, out var guestId)
            || string.IsNullOrEmpty(guestId)
            || !Guid.TryParse(guestId, out _))
        {
            guestId = Guid.NewGuid().ToString();
            _logger.LogDebug("New guest player assigned id {GuestId}", guestId);
            http.Response.Cookies.Append(GuestIdCookieName, guestId, BuildCookieOptions(http));
        }

        string? cookieName = null;
        if (http.Request.Cookies.TryGetValue(GuestNameCookieName, out var rawCookieName) &&
            !string.IsNullOrWhiteSpace(rawCookieName))
        {
            try
            {
                var unescaped = Uri.UnescapeDataString(rawCookieName).Trim();
                if (unescaped.Length is > 0 and <= MaxUserNameLength)
                    cookieName = unescaped;
            }
            catch
            {
                // Ignore malformed cookie value
            }
        }

        return (guestId, true, cookieName);
    }

    private CookieOptions BuildCookieOptions(HttpContext http)
    {
        var opts = _optionsMonitor.CurrentValue;
        var secure = opts.GuestCookieSecurePolicy switch
        {
            CookieSecurePolicy.Always => true,
            CookieSecurePolicy.None => false,
            _ => http.Request.IsHttps || opts.GuestCookieSameSite == SameSiteMode.None,
        };

        return new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = opts.GuestCookieSameSite,
            Expires = DateTimeOffset.UtcNow.AddDays(30),
        };
    }
}
