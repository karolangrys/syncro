using Microsoft.Extensions.Options;

namespace Syncro.Persistence.Redis;

internal sealed class RedisOptionsValidator : IValidateOptions<RedisOptions>
{
    public ValidateOptionsResult Validate(string? name, RedisOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
            return ValidateOptionsResult.Fail("Redis:ConnectionString must not be empty.");
        return ValidateOptionsResult.Success;
    }
}
