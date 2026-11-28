using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Syncro.AspNetCore.SignalR;

public static class EndpointRouteBuilderExtensions
{
    /// <summary>Maps the Syncro SignalR hub at <paramref name="pattern"/> (default: <c>/syncro</c>).</summary>
    public static IEndpointConventionBuilder MapSyncroHub(
        this IEndpointRouteBuilder endpoints,
        string pattern = "/syncro")
        => endpoints.MapHub<SyncroHub>(pattern);
}
