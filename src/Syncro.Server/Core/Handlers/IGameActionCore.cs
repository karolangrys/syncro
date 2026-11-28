using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core.Handlers;

internal readonly record struct ApplyCoreResult(
    ActionAck Ack,
    GameState? NewState = null,
    IGameLifecycle? Runtime = null,
    bool GameFinished = false,
    IReadOnlyList<GameEvent>? Events = null,
    IReadOnlyList<string>? AffectedPlayers = null,
    bool GameAborted = false,
    string? AbortedByPlayerId = null);

/// <summary>
/// Executes the core apply-save and post-apply pipeline for a single game action or timer expiration.
/// Must be called from within an active distributed lock scope (via <see cref="Syncro.Server.Abstractions.Locking.IDistributedGameExecutor"/>).
/// </summary>
internal interface IGameActionCore
{
    Task<ApplyCoreResult> ApplyCoreAsync(
        GameState currentState,
        string actionType,
        string? payload,
        string playerId,
        Guid lobbyId,
        CancellationToken ct);

    Task<ApplyCoreResult> ApplyTimerCoreAsync(
        GameState currentState,
        string timerName,
        Guid lobbyId,
        CancellationToken ct);
}
