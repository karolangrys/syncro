using Syncro.Contracts;

namespace Syncro.Runtime.Abstractions;

public abstract record ActionResult
{
    private ActionResult() { }

    public sealed record Accepted(
        GameState NewState,
        IReadOnlyList<GameEvent> Events,
        IReadOnlyList<string>? AffectedPlayers = null) : ActionResult
    {
        public Accepted(GameState newState) : this(newState, Array.Empty<GameEvent>(), null) { }
    }

    public sealed record Rejected(
        SyncroReasonCode Reason,
        string? ErrorCode = null,
        string? Message = null) : ActionResult;
}
