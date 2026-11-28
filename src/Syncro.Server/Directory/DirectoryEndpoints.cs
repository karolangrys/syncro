using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;

namespace Syncro.AspNetCore.Directory;

internal sealed class DirectoryEndpoints
{
    private const int MaxInviteCollisionRetries = 5;

    private readonly ILobbyDirectory _lobbyDirectory;
    private readonly ILobbyRoutingStore _routingStore;
    private readonly IInviteCodeStore _inviteCodeStore;
    private readonly ILobbyBanStore _banStore;
    private readonly IShardHealthRegistry _shardHealth;
    private readonly IOwnershipStore _ownershipStore;
    private readonly ITokenService _tokenService;
    private readonly IShardSelector _shardSelector;
    private readonly IPlayerIdentityResolver _identityResolver;
    private readonly IOptionsMonitor<DirectoryOptions> _optionsMonitor;
    private readonly ILogger<DirectoryEndpoints> _logger;

    public DirectoryEndpoints(
        ILobbyDirectory lobbyDirectory,
        ILobbyRoutingStore routingStore,
        IInviteCodeStore inviteCodeStore,
        ILobbyBanStore banStore,
        IShardHealthRegistry shardHealth,
        IOwnershipStore ownershipStore,
        ITokenService tokenService,
        IShardSelector shardSelector,
        IPlayerIdentityResolver identityResolver,
        IOptionsMonitor<DirectoryOptions> optionsMonitor,
        ILogger<DirectoryEndpoints> logger)
    {
        _lobbyDirectory   = lobbyDirectory;
        _routingStore     = routingStore;
        _inviteCodeStore  = inviteCodeStore;
        _banStore         = banStore;
        _shardHealth      = shardHealth;
        _ownershipStore   = ownershipStore;
        _tokenService     = tokenService;
        _shardSelector    = shardSelector;
        _identityResolver = identityResolver;
        _optionsMonitor   = optionsMonitor;
        _logger           = logger;
    }

    public async Task<IResult> CreateLobby(HttpContext http, CreateLobbyRequest? request, CancellationToken ct)
    {
        var (playerId, isGuest, userName, validationError) = _identityResolver.Resolve(http, request?.UserName);
        if (validationError is not null) return validationError;

        var server = await _shardSelector.SelectShardAsync(http, ct: ct).ConfigureAwait(false);
        if (server is null)
        {
            _logger.LogError("No healthy shard servers available to handle CreateLobby request");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var lobbyId = Guid.NewGuid();
        var inviteCode = await GenerateUniqueInviteCodeAsync(ct).ConfigureAwait(false);
        var lobbyTtl = _optionsMonitor.CurrentValue.LobbyTtl;

        await _lobbyDirectory.CreateLobbyAsync(lobbyId, playerId, server.Id, server.BaseUrl, inviteCode, lobbyTtl, ct).ConfigureAwait(false);

        var (token, expiresUtc) = _tokenService.CreateToken(playerId, lobbyId, server.Id, userName);

        var connection = new SyncroConnectionInfo(server.BaseUrl, token, lobbyId, expiresUtc, playerId, isGuest);
        return Results.Ok(new CreateLobbyResponse(connection, inviteCode));
    }

    public async Task<IResult> GetServer(HttpContext http, GetServerRequest? request, CancellationToken ct)
    {
        var lobbyId = request?.LobbyId;
        var inviteCode = request?.InviteCode;

        if (lobbyId == null && string.IsNullOrEmpty(inviteCode))
            return Results.BadRequest("Provide lobbyId or inviteCode");

        if (lobbyId == null)
        {
            inviteCode = inviteCode!.ToUpperInvariant();
            if (inviteCode.Length != InviteCodeGenerator.CodeLength || inviteCode.AsSpan().ContainsAnyExcept(InviteCodeGenerator.AlphabetValues))
                return Results.BadRequest("Invalid invite code format");

            lobbyId = await _inviteCodeStore.GetLobbyByInviteCodeAsync(inviteCode, ct).ConfigureAwait(false);
            if (lobbyId == null)
                return Results.NotFound("Invite code not found");
        }

        var (serverBaseUrl, serverId) = await _routingStore.GetLobbyServerInfoAsync(lobbyId.Value, ct).ConfigureAwait(false);
        if (serverBaseUrl == null)
            return Results.NotFound("Lobby not found");

        if (serverId == null)
        {
            _logger.LogError("Lobby {LobbyId} has no serverId stored — cannot issue token with unknown audience", lobbyId.Value);
            return Results.Problem("Server identity unavailable for this lobby", statusCode: StatusCodes.Status500InternalServerError);
        }

        var (playerId, isGuest, userName, validationError) = _identityResolver.Resolve(http, request?.UserName);
        if (validationError is not null) return validationError;

        if (await _banStore.IsPlayerBannedAsync(lobbyId.Value, playerId, ct).ConfigureAwait(false))
        {
            return Results.Json(
                new { reasonCode = (string)SyncroReasonCode.Banned, message = "You are banned from this lobby" },
                statusCode: StatusCodes.Status403Forbidden);
        }

        var lobbyTtl = _optionsMonitor.CurrentValue.LobbyTtl;

        // Automatic shard failover: if the assigned shard stopped reporting heartbeats, re-route to a live shard
        if (!await _shardHealth.IsShardHealthyAsync(serverId, ct).ConfigureAwait(false))
        {
            var replacement = await _shardSelector.SelectShardAsync(http, excludeShardId: serverId, ct: ct).ConfigureAwait(false);
            if (replacement is null)
            {
                _logger.LogError("Lobby {LobbyId} shard '{DeadShard}' is unhealthy and no healthy replacement shard is available", lobbyId.Value, serverId);
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            _logger.LogWarning(
                "Shard '{DeadShard}' is unhealthy — failing over lobby {LobbyId} to shard '{NewShard}' ({NewUrl})",
                serverId, lobbyId.Value, replacement.Id, replacement.BaseUrl);

            await _routingStore.UpdateLobbyServerAsync(lobbyId.Value, replacement.Id, replacement.BaseUrl, lobbyTtl, ct).ConfigureAwait(false);
            await _ownershipStore.ReleaseAsync(lobbyId.Value, serverId, ct).ConfigureAwait(false);

            serverId = replacement.Id;
            serverBaseUrl = replacement.BaseUrl;
        }

        await _lobbyDirectory.RefreshTtlAsync(lobbyId.Value, lobbyTtl, ct).ConfigureAwait(false);
        var resolvedInviteCode = inviteCode ?? await _inviteCodeStore.GetInviteCodeAsync(lobbyId.Value, ct).ConfigureAwait(false);

        var (token, expiresUtc) = _tokenService.CreateToken(playerId, lobbyId.Value, serverId, userName);

        var connection = new SyncroConnectionInfo(serverBaseUrl, token, lobbyId.Value, expiresUtc, playerId, isGuest);
        return Results.Ok(new DirectoryServerResponse(connection, resolvedInviteCode));
    }

    private async Task<string> GenerateUniqueInviteCodeAsync(CancellationToken ct)
    {
        for (var i = 0; i < MaxInviteCollisionRetries; i++)
        {
            var candidate = InviteCodeGenerator.Generate();
            var existing = await _inviteCodeStore.GetLobbyByInviteCodeAsync(candidate, ct).ConfigureAwait(false);
            if (existing is null)
                return candidate;
        }
        return InviteCodeGenerator.Generate();
    }
}
