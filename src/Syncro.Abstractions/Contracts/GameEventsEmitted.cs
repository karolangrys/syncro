namespace Syncro.Contracts;

/// <summary>
/// Broadcasted when a game action produces domain events.
/// </summary>
public sealed record GameEventsEmitted(
    Guid LobbyId,
    Guid GameId,
    long Revision,
    IReadOnlyList<GameEvent> Events);
