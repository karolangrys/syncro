using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Syncro.AspNetCore.Directory;
using Syncro.AspNetCore.SignalR;
using Syncro.Server.Abstractions;

namespace Syncro.Server;

public static class SyncroAuthenticationDefaults
{
    public const string AuthenticationScheme = "SyncroJwt";
    public const string HubAuthorizationPolicy = "SyncroHubPolicy";
}

public static class SyncroServerExtensions
{
    /// <summary>
    /// Registers dedicated JWT Bearer authentication for the Syncro SignalR Hub under the
    /// <c>SyncroJwt</c> scheme, isolating lobby handshake tokens from any application-level
    /// user authentication (e.g. Cookies / OIDC).
    /// </summary>
    public static IServiceCollection AddSyncroJwtAuthentication(
        this IServiceCollection services,
        string hubPathPrefix = "/syncro")
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

        services.AddAuthentication()
            .AddJwtBearer(SyncroAuthenticationDefaults.AuthenticationScheme);

        services.AddSingleton<IConfigureOptions<JwtBearerOptions>>(sp =>
        {
            var jwtOpts = sp.GetRequiredService<IOptions<JwtOptions>>().Value;
            var syncroOpts = sp.GetRequiredService<IOptions<SyncroOptions>>().Value;
            var config = sp.GetService<IConfiguration>();
            var validAudience = !string.IsNullOrWhiteSpace(config?["Syncro:ServerId"])
                ? config!["Syncro:ServerId"]!
                : syncroOpts.InstanceId;

            return new ConfigureNamedOptions<JwtBearerOptions>(
                SyncroAuthenticationDefaults.AuthenticationScheme,
                options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOpts.Key)),
                        ValidateIssuer = !string.IsNullOrWhiteSpace(jwtOpts.Issuer),
                        ValidIssuer = jwtOpts.Issuer,
                        ValidateAudience = true,
                        ValidAudience = validAudience,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(5),
                    };

                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = ctx =>
                        {
                            var accessToken = ctx.Request.Query["access_token"];
                            if (!string.IsNullOrEmpty(accessToken) &&
                                ctx.HttpContext.Request.Path.StartsWithSegments(hubPathPrefix))
                            {
                                ctx.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        },
                    };
                });
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(SyncroAuthenticationDefaults.HubAuthorizationPolicy, policy =>
                policy.AddAuthenticationSchemes(SyncroAuthenticationDefaults.AuthenticationScheme)
                      .RequireAuthenticatedUser());

        return services;
    }

    /// <summary>
    /// Registers an all-in-one Syncro host (Directory HTTP API + SignalR Game Server Hub + JWT auth +
    /// InMemory persistence fallback) in a single ASP.NET Core process.
    /// Call <c>AddSyncroRedis()</c> before or after to switch persistence to Redis.
    /// </summary>
    public static IServiceCollection AddSyncroServer(
        this IServiceCollection services,
        string hubPathPrefix = "/syncro")
    {
        // Generate an in-process signing key once if Jwt:Key is not provided in single-host mode.
        var generatedDevKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        services.AddSyncroDirectory();
        services.AddSyncroSignalR();

        services.PostConfigure<DirectoryOptions>(opts =>
        {
            if (opts.ShardServers.Count == 0)
                opts.AllowSelfHostedShard = true;
        });

        services.AddOptions<JwtOptions>()
            .PostConfigure<IOptions<DirectoryOptions>>((jwtOpts, dirOpts) =>
            {
                if (string.IsNullOrWhiteSpace(jwtOpts.Key) && dirOpts.Value.ShardServers.Count == 0)
                {
                    jwtOpts.Key = generatedDevKey;
                }
            });

        services.AddSyncroJwtAuthentication(hubPathPrefix);
        return services;
    }

    /// <summary>
    /// Maps both the Syncro Directory HTTP API (<paramref name="apiPrefix"/>) and
    /// the Syncro SignalR Hub (<paramref name="hubPattern"/>) on a single host.
    /// </summary>
    public static IEndpointRouteBuilder MapSyncro(
        this IEndpointRouteBuilder endpoints,
        string apiPrefix = "/api",
        string hubPattern = "/syncro")
    {
        endpoints.MapSyncroDirectoryApi(apiPrefix);
        endpoints.MapSyncroHub(hubPattern);
        return endpoints;
    }
}
