using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Syncro.Contracts;

namespace Syncro.AspNetCore.Directory;

public static class EndpointRouteBuilderExtensions
{
    public static IEndpointRouteBuilder MapSyncroDirectoryApi(
        this IEndpointRouteBuilder endpoints,
        string prefix = "/api")
    {
        var group = endpoints.MapGroup(prefix);

        var createLobby = group.MapPost("/lobbies",
            (HttpContext http, CreateLobbyRequest? request, DirectoryEndpoints ep, CancellationToken ct) =>
                ep.CreateLobby(http, request, ct));

        var getServer = group.MapPost("/server",
            (HttpContext http, GetServerRequest? request, DirectoryEndpoints ep, CancellationToken ct) =>
                ep.GetServer(http, request, ct));

        if (HasRateLimitingPolicy(endpoints))
        {
            createLobby.RequireRateLimiting(ServiceCollectionExtensions.CreateLobbyPolicy);
            getServer.RequireRateLimiting(ServiceCollectionExtensions.GetServerPolicy);
        }

        return endpoints;
    }

    private static bool HasRateLimitingPolicy(IEndpointRouteBuilder endpoints)
    {
        var rateLimiterOptions = endpoints.ServiceProvider.GetService<IOptions<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>>();
        return rateLimiterOptions is not null;
    }
}
