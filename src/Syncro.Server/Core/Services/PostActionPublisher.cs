using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core.Handlers;

namespace Syncro.Server.Core.Services;

internal sealed class PostActionPublisher : IPostActionPublisher
{
    private readonly IGameStatePublisher _statePublisher;
    private readonly IGameStateBroadcaster _stateBroadcaster;
    private readonly ILobbyBroadcaster _lobbyBroadcaster;
    private readonly IGameFinalizationService? _finalizationService;
    private readonly ILogger<PostActionPublisher> _logger;

    public PostActionPublisher(
        IGameStatePublisher statePublisher,
        IGameStateBroadcaster stateBroadcaster,
        ILobbyBroadcaster lobbyBroadcaster,
        ILogger<PostActionPublisher> logger,
        IGameFinalizationService? finalizationService = null)
    {
        _statePublisher = statePublisher;
        _stateBroadcaster = stateBroadcaster;
        _lobbyBroadcaster = lobbyBroadcaster;
        _finalizationService = finalizationService;
        _logger = logger;
    }

    public async Task PublishResultAsync(Guid lobbyId, ApplyCoreResult result, CancellationToken ct)
    {
        if (!result.Ack.Accepted || result.NewState is null || result.Runtime is null)
            return;

        // 1. Final / updated public + private game states
        try
        {
            await _statePublisher.PublishStateAsync(lobbyId, result.Runtime, result.NewState, result.AffectedPlayers, ct).ConfigureAwait(false);
            _logger.LogDebug("State published for game {GameId} in lobby {LobbyId}, revision {Revision}",
                result.NewState.GameId, lobbyId, result.NewState.Revision);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish state for game {GameId} in lobby {LobbyId}",
                result.NewState.GameId, lobbyId);
        }

        // 2. Emitted domain game events
        if (result.Events is { Count: > 0 })
        {
            try
            {
                await _stateBroadcaster.BroadcastGameEventsAsync(lobbyId,
                    new GameEventsEmitted(lobbyId, result.NewState.GameId, result.NewState.Revision, result.Events), ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to broadcast game events for game {GameId} in lobby {LobbyId}",
                    result.NewState.GameId, lobbyId);
            }
        }

        // 3. Terminal game event (GameFinished / GameAborted) BEFORE clearing ActiveGame on clients
        if (result.GameFinished)
        {
            try
            {
                await _lobbyBroadcaster.BroadcastGameFinishedAsync(lobbyId,
                    new GameFinished(lobbyId, result.NewState.GameId), ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to broadcast game finished for game {GameId} in lobby {LobbyId}",
                    result.NewState.GameId, lobbyId);
            }
        }
        else if (result.GameAborted)
        {
            try
            {
                await _lobbyBroadcaster.BroadcastGameAbortedAsync(
                    lobbyId,
                    new GameAborted(lobbyId, result.NewState.GameId, result.AbortedByPlayerId ?? SyncroConstants.SystemPlayerId),
                    ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to broadcast game aborted for game {GameId} in lobby {LobbyId}",
                    result.NewState.GameId, lobbyId);
            }
        }

        // 4. Updated lobby roster (roles & ready reset) and game snapshot (ActiveGame = null)
        if ((result.GameFinished || result.GameAborted) && _finalizationService is not null)
        {
            try
            {
                await _finalizationService.BroadcastPostGameLobbyStateAsync(lobbyId, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to broadcast post-game lobby state for game {GameId} in lobby {LobbyId}",
                    result.NewState.GameId, lobbyId);
            }
        }
    }
}
