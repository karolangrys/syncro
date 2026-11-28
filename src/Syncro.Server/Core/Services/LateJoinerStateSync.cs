using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;

namespace Syncro.Server.Core.Services;

internal sealed class LateJoinerStateSync
{
    private readonly IGameStateBroadcaster _stateBroadcaster;
    private readonly IGameStateStore? _stateStore;
    private readonly IGameRuntimeRegistry? _runtimeRegistry;

    public LateJoinerStateSync(
        IGameStateBroadcaster stateBroadcaster,
        IGameStateStore? stateStore = null,
        IGameRuntimeRegistry? runtimeRegistry = null)
    {
        _stateBroadcaster = stateBroadcaster;
        _stateStore = stateStore;
        _runtimeRegistry = runtimeRegistry;
    }

    public async Task SyncAsync(
        string playerId,
        ActiveLobbyGame? activeGame,
        LobbyPlayerRole role,
        LobbyGamesSnapshot snapshot,
        CancellationToken ct)
    {
        if (activeGame?.IsActive == true)
        {
            if (role == LobbyPlayerRole.Spectating)
            {
                await _stateBroadcaster.SendPublicStatePendingToPlayerAsync(
                    playerId,
                    new PublicStatePending(snapshot.LobbyId, activeGame.GameId),
                    ct).ConfigureAwait(false);
            }
            else
            {
                await _stateBroadcaster.SendGameInProgressToPlayerAsync(
                    playerId,
                    new GameInProgress(snapshot.LobbyId, activeGame.GameId, activeGame.GameType),
                    ct).ConfigureAwait(false);
            }

            // Immediately push the latest public (and private, if Playing) state to the joining/rejoining player
            // so neither reconnecting players nor late spectators get stuck waiting for a future action.
            if (_stateStore is not null &&
                _runtimeRegistry is not null &&
                _runtimeRegistry.TryGetRuntime(activeGame.GameType, out var runtime))
            {
                var state = await _stateStore.LoadAsync(activeGame.GameId, ct).ConfigureAwait(false);
                if (state is not null)
                {
                    if (role == LobbyPlayerRole.Playing && runtime is IPrivateViewRenderer priv)
                    {
                        var privView = priv.RenderPrivateView(state, playerId);
                        if (privView.HasValue)
                        {
                            await _stateBroadcaster.SendPrivateStateToPlayerAsync(
                                playerId,
                                new PrivateStateUpdated(snapshot.LobbyId, state.GameId, state.GameType, state.Revision, privView.Value),
                                ct).ConfigureAwait(false);
                        }
                    }
                }
            }
        }

        await _stateBroadcaster.SendLobbyGamesUpdatedToPlayerAsync(
            playerId,
            new LobbyGamesUpdated(snapshot),
            ct).ConfigureAwait(false);
    }
}
