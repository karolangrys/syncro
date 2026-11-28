using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;

namespace Syncro.AspNetCore.Directory;

internal sealed class DirectoryOptionsValidator : IValidateOptions<DirectoryOptions>
{
    private readonly ILogger<DirectoryOptionsValidator> _logger;

    public DirectoryOptionsValidator(ILogger<DirectoryOptionsValidator> logger)
    {
        _logger = logger;
    }

    public ValidateOptionsResult Validate(string? name, DirectoryOptions options)
    {
        if (options.ShardServers.Count == 0 && !options.AllowSelfHostedShard)
            return ValidateOptionsResult.Fail("Directory:ShardServers cannot be empty unless AllowSelfHostedShard is enabled.");
        if (options.ShardServers.Any(s => string.IsNullOrWhiteSpace(s.Id)))
            return ValidateOptionsResult.Fail("All Directory:ShardServers entries must have a non-empty Id.");
        if (options.ShardServers.Any(s => string.IsNullOrWhiteSpace(s.BaseUrl)))
            return ValidateOptionsResult.Fail("All Directory:ShardServers entries must have a non-empty BaseUrl.");
        if (options.LobbyTtl <= TimeSpan.Zero)
            return ValidateOptionsResult.Fail("Directory:LobbyTtl must be greater than zero.");
        if (options.GuestCookieSameSite == SameSiteMode.None && options.GuestCookieSecurePolicy == CookieSecurePolicy.None)
            return ValidateOptionsResult.Fail("GuestCookieSecurePolicy cannot be None when GuestCookieSameSite is None.");

        if (options.LobbyTtl != SyncroDefaults.LobbyTtl)
        {
            _logger.LogWarning(
                "Directory:LobbyTtl ({LobbyTtl}) differs from SyncroDefaults.LobbyTtl ({DefaultTtl}). " +
                "Ensure this matches Shard:LobbyTtl on the GameServer to avoid lobby expiration drift",
                options.LobbyTtl, SyncroDefaults.LobbyTtl);
        }

        return ValidateOptionsResult.Success;
    }
}
