using Microsoft.Extensions.Options;

namespace Syncro.AspNetCore.Directory;

internal sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Key))
            return ValidateOptionsResult.Fail("Jwt:Key must be set. Use user-secrets or an environment variable (Jwt__Key).");
        if (options.Key.Length < 32)
            return ValidateOptionsResult.Fail("Jwt:Key must be at least 32 characters for HMAC-SHA256.");
        if (string.IsNullOrWhiteSpace(options.Issuer))
            return ValidateOptionsResult.Fail("Jwt:Issuer must be set.");
        if (options.TokenTtlSeconds <= 0)
            return ValidateOptionsResult.Fail("TokenTtlSeconds must be greater than 0");
        return ValidateOptionsResult.Success;
    }
}
