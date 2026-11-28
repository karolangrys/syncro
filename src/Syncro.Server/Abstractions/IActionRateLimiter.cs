namespace Syncro.Server.Abstractions;

public interface IActionRateLimiter
{
    /// <summary>
    /// Checks whether the player is within the allowed action rate.
    /// Returns false if rate-limited, along with how many ms to wait before retrying.
    /// </summary>
    bool IsAllowed(string playerId, out int retryAfterMs);

    /// <summary>Clears tracking state for a player (call on disconnect/leave).</summary>
    void Clear(string playerId);
}
