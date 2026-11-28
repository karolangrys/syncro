using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Timers;

namespace Syncro.Server.Core.Handlers;

internal sealed class StartGameHandler : IStartGameHandler
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly record struct StartGameResult(
        CommandResult Command,
        LobbyGamesSnapshot? BroadcastSnapshot,
        GameState? State,
        IGameLifecycle? Runtime);

    private readonly IGameRuntimeRegistry _runtimeRegistry;
    private readonly GameCreationValidator _creationValidator;
    private readonly GameStateFactory _stateFactory;
    private readonly GameRegistrar _registrar;
    private readonly IGameStatePublisher _statePublisher;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly IGameTimerExecutor _timerExecutor;
    private readonly IDistributedGameExecutor _executor;
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<StartGameHandler> _logger;

    public StartGameHandler(
        IGameRuntimeRegistry runtimeRegistry,
        GameCreationValidator creationValidator,
        GameStateFactory stateFactory,
        GameRegistrar registrar,
        IGameStatePublisher statePublisher,
        ILobbyBroadcaster lobbyBroadcaster,
        IGameTimerExecutor timerExecutor,
        IDistributedGameExecutor executor,
        ILobbyGameDirectory gameDirectory,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<StartGameHandler> logger)
    {
        _runtimeRegistry = runtimeRegistry;
        _creationValidator = creationValidator;
        _stateFactory = stateFactory;
        _registrar = registrar;
        _statePublisher = statePublisher;
        _lobbyBroadcaster = lobbyBroadcaster;
        _timerExecutor = timerExecutor;
        _executor = executor;
        _gameDirectory = gameDirectory;
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<CommandResult> HandleAsync(StartGameRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default)
    {
        if (!_runtimeRegistry.TryGetRuntime(request.GameType, out var runtime))
            return new CommandResult(false, SyncroReasonCode.InvalidRequest, $"Unknown game type: {request.GameType}");

        var preSnapshot = await _gameDirectory.GetSnapshotAsync(request.LobbyId, ct).ConfigureAwait(false);
        if (preSnapshot.ActiveGame?.IsActive == true)
            return new CommandResult(false, SyncroReasonCode.Conflict, "Active game already exists");

        var result = await _executor.ExecuteAsync(
            request.LobbyId,
            operation: innerCt => ExecuteStartGameAsync(request, callerId, runtime, innerCt),
            onNotOwner: _ =>
            {
                _logger.LogInformation("StartGame ownership denied for lobby {LobbyId}, owned by another instance", request.LobbyId);
                return Task.FromResult(new StartGameResult(new CommandResult(false, SyncroReasonCode.NotOwner, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs), null, null, null));
            },
            onLockTimeout: _ =>
            {
                _logger.LogWarning("StartGame lock timeout for lobby {LobbyId}", request.LobbyId);
                return Task.FromResult(new StartGameResult(new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs), null, null, null));
            },
            ct: ct).ConfigureAwait(false);

        if (result.BroadcastSnapshot is null || result.State is null || result.Runtime is null)
            return result.Command;

        await _lobbyBroadcaster.BroadcastLobbyGamesAsync(request.LobbyId, new LobbyGamesUpdated(result.BroadcastSnapshot), ct).ConfigureAwait(false);
        await _statePublisher.PublishStateAsync(request.LobbyId, result.Runtime, result.State, null, ct).ConfigureAwait(false);

        return result.Command;
    }

    private async Task<StartGameResult> ExecuteStartGameAsync(StartGameRequest request, string callerId, IGameLifecycle runtime, CancellationToken ct)
    {
        var (validationError, snapshot, players) = await _creationValidator.ValidateAsync(request.LobbyId, runtime, ct).ConfigureAwait(false);
        if (validationError is not null)
            return new StartGameResult(validationError, null, null, null);

        var gameId = Guid.NewGuid();
        var (state, factoryError) = await _stateFactory.CreateAsync(runtime, gameId, request.LobbyId, callerId, players, request.Config, ct).ConfigureAwait(false);
        if (factoryError is not null)
            return new StartGameResult(factoryError, null, null, null);

        var (saved, broadcastSnapshot) = await _registrar.RegisterAsync(state!, snapshot, players, ct).ConfigureAwait(false);
        if (!saved)
            return new StartGameResult(new CommandResult(false, SyncroReasonCode.Conflict, "Failed to save game state"), null, null, null);

        // Schedule initial timers INSIDE the lobby lock so fast Revision-1 actions cannot be overwritten by Revision-0 timers
        _timerExecutor.ScheduleIfNeeded(runtime, state!, request.LobbyId);

        _logger.LogInformation("Game {GameId} ({GameType}) started in lobby {LobbyId} by {PlayerId}",
            gameId, request.GameType, request.LobbyId, callerId);

        var command = new CommandResult(
            true,
            SyncroReasonCode.Ok,
            "Game started",
            Payload: JsonSerializer.SerializeToElement(new { GameId = gameId }, WebJsonOptions));
        return new StartGameResult(command, broadcastSnapshot, state, runtime);
    }
}
