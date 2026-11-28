using Microsoft.AspNetCore.Http;

namespace Syncro.AspNetCore.Directory;

public interface IPlayerIdentityResolver
{
    /// <summary>
    /// Resolves the player identity from the HTTP context.
    /// For authenticated users reads claims; for unauthenticated users reads/creates a guest cookie.
    /// </summary>
    (string PlayerId, bool IsGuest, string? UserName, IResult? ValidationError) Resolve(HttpContext http, string? requestUserName);
}
