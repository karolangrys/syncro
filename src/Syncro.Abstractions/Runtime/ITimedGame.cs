namespace Syncro.Runtime.Abstractions;

/// <summary>
/// Optional extension of <see cref="IGameLifecycle"/> for games that use server-side timers.
/// Timer expirations are delivered exclusively via <see cref="OnTimerExpiredAsync"/> so players
/// can never spoof timer expirations via client-sent actions.
/// </summary>
public interface ITimedGame : IGameLifecycle
{
    /// <summary>
    /// Returns the active timers for the current game state.
    /// Keys are timer names; values are the delay until firing, or <c>null</c> to cancel that timer.
    /// Any previously scheduled timer omitted from the returned dictionary is also cancelled automatically.
    /// </summary>
    IReadOnlyDictionary<string, TimeSpan?> GetGameTimers(GameState state);

    /// <summary>
    /// Invoked by the server when a scheduled game timer expires.
    /// </summary>
    Task<ActionResult> OnTimerExpiredAsync(
        GameState current,
        string timerName,
        CancellationToken cancellationToken = default);
}
