using System.Text.Json;
using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Abstractions.Services;

namespace Syncro.Server.Core.Services;

internal sealed class GameQueryService : IGameQueryService
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly IGameStateStore _gameStateStore;
    private readonly IGameEventStore _gameEventStore;
    private readonly IGameRuntimeRegistry _runtimeRegistry;
    private readonly IGameAuthorizationService _authService;
    private readonly ILogger<GameQueryService> _logger;

    public GameQueryService(
        ILobbyGameDirectory gameDirectory,
        IGameStateStore gameStateStore,
        IGameEventStore gameEventStore,
        IGameRuntimeRegistry runtimeRegistry,
        IGameAuthorizationService authService,
        ILogger<GameQueryService> logger)
    {
        _gameDirectory = gameDirectory;
        _gameStateStore = gameStateStore;
        _gameEventStore = gameEventStore;
        _runtimeRegistry = runtimeRegistry;
        _authService = authService;
        _logger = logger;
    }

    public async Task<CommandResult> GetLobbyGamesSnapshotAsync(Guid lobbyId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!TokenLobbyValidator.IsValid(tokenLobbyId, lobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        if (!await _authService.IsInLobbyAsync(lobbyId, callerId, ct).ConfigureAwait(false))
            return new CommandResult(false, SyncroReasonCode.Unauthorized, "Player not in lobby");

        var snapshot = await _gameDirectory.GetSnapshotAsync(lobbyId, ct).ConfigureAwait(false);
        return new CommandResult(true, SyncroReasonCode.Ok, Payload: JsonSerializer.SerializeToElement(snapshot, WebJsonOptions));
    }

    public async Task<CommandResult> RequestFullStateAsync(RequestFullStateRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!TokenLobbyValidator.IsValid(tokenLobbyId, request.LobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        if (!await _authService.IsInLobbyAsync(request.LobbyId, callerId, ct).ConfigureAwait(false))
            return new CommandResult(false, SyncroReasonCode.Unauthorized, "Player not in lobby");

        var snapshot = await _gameDirectory.GetSnapshotAsync(request.LobbyId, ct).ConfigureAwait(false);
        var isActiveGame = snapshot.ActiveGame?.GameId == request.GameId;
        var isHistoricalLobbyGame = snapshot.Games.Any(g => g.GameId == request.GameId);
        if (!isActiveGame && !isHistoricalLobbyGame)
            return new CommandResult(false, SyncroReasonCode.NotFound, "Game not found in lobby");

        var state = await _gameStateStore.LoadAsync(request.GameId, ct).ConfigureAwait(false);
        if (state == null || state.LobbyId != request.LobbyId)
            return new CommandResult(false, SyncroReasonCode.NotFound, "Game not found");

        if (!_runtimeRegistry.TryGetRuntime(state.GameType, out var runtime))
        {
            _logger.LogError("Unknown game type '{GameType}' for game {GameId} in lobby {LobbyId}", state.GameType, request.GameId, request.LobbyId);
            return new CommandResult(false, SyncroReasonCode.GameError, "Unsupported game type");
        }

        JsonElement? publicView = runtime is IPublicViewRenderer pub
            ? pub.RenderPublicView(state)
            : state.Data;

        var caller = await _authService.GetPlayingPlayerAsync(request.LobbyId, callerId, ct).ConfigureAwait(false);
        var privateView = caller is not null && runtime is IPrivateViewRenderer priv
            ? priv.RenderPrivateView(state, callerId)
            : null;

        return new CommandResult(
            true,
            SyncroReasonCode.Ok,
            Payload: JsonSerializer.SerializeToElement(
                new FullStateResponse(request.GameId, state.Revision, publicView, privateView),
                WebJsonOptions));
    }

    public async Task<CommandResult> GetGameEventsAsync(GetGameEventsRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!TokenLobbyValidator.IsValid(tokenLobbyId, request.LobbyId))
            return TokenLobbyValidator.UnauthorizedResult();

        if (!await _authService.IsInLobbyAsync(request.LobbyId, callerId, ct).ConfigureAwait(false))
            return new CommandResult(false, SyncroReasonCode.Unauthorized, "Player not in lobby");

        var snapshot = await _gameDirectory.GetSnapshotAsync(request.LobbyId, ct).ConfigureAwait(false);
        if (snapshot.Games.All(g => g.GameId != request.GameId))
            return new CommandResult(false, SyncroReasonCode.NotFound, "Game not found");

        var events = await _gameEventStore.GetEventsAsync(request.GameId, request.FromRevision, ct).ConfigureAwait(false);
        return new CommandResult(
            true,
            SyncroReasonCode.Ok,
            Payload: JsonSerializer.SerializeToElement(
                new GetGameEventsResponse(request.GameId, events),
                WebJsonOptions));
    }
}
