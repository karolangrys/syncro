using System.Text.Json;
using Microsoft.Extensions.Logging;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Services;

namespace Syncro.Server.Core.Services;

internal sealed class GameStatePublisher : IGameStatePublisher
{
    private readonly ILobbyPlayerDirectory _playerDirectory;
    private readonly IGameStateBroadcaster _broadcaster;
    private readonly ILogger<GameStatePublisher> _logger;

    public GameStatePublisher(
        ILobbyPlayerDirectory playerDirectory,
        IGameStateBroadcaster broadcaster,
        ILogger<GameStatePublisher> logger)
    {
        _playerDirectory = playerDirectory;
        _broadcaster = broadcaster;
        _logger = logger;
    }

    public async Task PublishStateAsync(
        Guid lobbyId,
        IGameLifecycle runtime,
        GameState state,
        IReadOnlyList<string>? affectedPlayers = null,
        CancellationToken ct = default)
    {
        try
        {
            // If IPublicViewRenderer is implemented, render the tailored view (null suppresses broadcast);
            // otherwise broadcast the raw GameState.Data by default as documented.
            JsonElement? publicView = runtime is IPublicViewRenderer publicRenderer
                ? publicRenderer.RenderPublicView(state)
                : state.Data;

            if (publicView.HasValue)
            {
                await _broadcaster.BroadcastPublicStateAsync(
                    lobbyId,
                    new PublicStateUpdated(lobbyId, state.GameId, state.GameType, state.Revision, publicView.Value),
                    ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to render or broadcast public state for game {GameId} in lobby {LobbyId}",
                state.GameId, lobbyId);
        }

        if (runtime is IPrivateViewRenderer privateRenderer)
        {
            var players = await _playerDirectory.GetPlayersAsync(lobbyId, ct).ConfigureAwait(false);
            var query = players.Where(p => p.Role == LobbyPlayerRole.Playing);
            if (affectedPlayers is not null)
            {
                var affectedSet = new HashSet<string>(affectedPlayers, StringComparer.Ordinal);
                query = query.Where(p => affectedSet.Contains(p.PlayerId));
            }

            var privateTasks = query.Select(p => SendPrivateSafeAsync(p.PlayerId, privateRenderer, state, ct));
            await Task.WhenAll(privateTasks).ConfigureAwait(false);
        }
    }

    private async Task SendPrivateSafeAsync(string playerId, IPrivateViewRenderer renderer, GameState state, CancellationToken ct)
    {
        try
        {
            var view = renderer.RenderPrivateView(state, playerId);
            if (!view.HasValue) return;
            await _broadcaster.SendPrivateStateToPlayerAsync(
                playerId,
                new PrivateStateUpdated(state.LobbyId, state.GameId, state.GameType, state.Revision, view.Value),
                ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send private state to player {PlayerId} for game {GameId}", playerId, state.GameId);
        }
    }
}
