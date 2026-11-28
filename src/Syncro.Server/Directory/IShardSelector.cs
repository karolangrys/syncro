using Microsoft.AspNetCore.Http;

namespace Syncro.AspNetCore.Directory;

public interface IShardSelector
{
    Task<ShardServerConfig?> SelectShardAsync(
        HttpContext? httpContext = null,
        string? excludeShardId = null,
        CancellationToken ct = default);
}
