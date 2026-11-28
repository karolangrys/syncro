using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core.Services;

internal sealed class LobbyRoleAssigner
{
    private readonly IGameRuntimeRegistry _runtimeRegistry;

    public LobbyRoleAssigner(IGameRuntimeRegistry runtimeRegistry)
    {
        _runtimeRegistry = runtimeRegistry;
    }

    public LobbyPlayerRole DetermineRole(ActiveLobbyGame? activeGame, string? playerId = null)
    {
        if (activeGame?.IsActive != true)
            return LobbyPlayerRole.Playing;

        // Reconnecting participant of an in-progress match keeps their Playing role
        if (!string.IsNullOrEmpty(playerId) &&
            activeGame.PlayerIds is not null &&
            activeGame.PlayerIds.Contains(playerId, StringComparer.Ordinal))
        {
            return LobbyPlayerRole.Playing;
        }

        return _runtimeRegistry.TryGetRuntime(activeGame.GameType, out var runtime) && runtime.SpectatingAllowed
            ? LobbyPlayerRole.Spectating
            : LobbyPlayerRole.Waiting;
    }
}
