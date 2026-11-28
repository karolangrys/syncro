using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;

namespace Syncro.Server.Core.Handlers;

internal sealed class GameStateFactory
{
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<GameStateFactory> _logger;

    public GameStateFactory(IOptionsMonitor<SyncroOptions> options, ILogger<GameStateFactory> logger)
    {
        _optionsMonitor = options;
        _logger = logger;
    }

    public async Task<(GameState? State, CommandResult? Error)> CreateAsync(
        IGameLifecycle runtime,
        Guid gameId,
        Guid lobbyId,
        string callerId,
        IReadOnlyList<LobbyPlayer> players,
        string? config,
        CancellationToken ct)
    {
        GameState state;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_optionsMonitor.CurrentValue.GameRuntimeTimeout);
        try
        {
            state = await runtime.CreateInitialStateAsync(gameId, lobbyId, callerId, players, config, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogError("CreateInitialStateAsync timed out for game type {GameType}", runtime.GameType);
            return (null, new CommandResult(false, SyncroReasonCode.GameError, "Game initialization failed"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Game runtime error in CreateInitialStateAsync for game type {GameType}", runtime.GameType);
            return (null, new CommandResult(false, SyncroReasonCode.GameError, "Game initialization failed"));
        }

        if (state.GameId != gameId || state.LobbyId != lobbyId || state.GameType != runtime.GameType)
        {
            _logger.LogError(
                "Runtime '{GameType}' returned GameState with mismatched identifiers: GameId={ReturnedGameId} (expected {GameId}), LobbyId={ReturnedLobbyId} (expected {LobbyId}), GameType={ReturnedGameType}",
                runtime.GameType, state.GameId, gameId, state.LobbyId, lobbyId, state.GameType);
            return (null, new CommandResult(false, SyncroReasonCode.GameError, "Game initialization failed"));
        }

        if (state.Revision < 0)
        {
            _logger.LogError("Runtime '{GameType}' returned GameState with negative Revision {Revision}", runtime.GameType, state.Revision);
            return (null, new CommandResult(false, SyncroReasonCode.GameError, "Game initialization failed"));
        }

        if (state.Status != SyncroGameStatus.Running)
        {
            _logger.LogError("Runtime '{GameType}' returned initial GameState with non-Running Status {Status}", runtime.GameType, state.Status);
            return (null, new CommandResult(false, SyncroReasonCode.GameError, "Game initialization failed"));
        }

        return (state, null);
    }
}
