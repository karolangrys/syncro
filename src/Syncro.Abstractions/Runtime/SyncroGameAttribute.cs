namespace Syncro.Runtime.Abstractions;

/// <summary>
/// Marks an <see cref="IGameLifecycle"/> implementation for automatic registration.
/// Use with <c>AddSyncroGamesFromAssembly</c> to register all decorated runtimes at once.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class SyncroGameAttribute : Attribute
{
    /// <summary>The unique game type identifier (e.g. "arithmetic", "chess").</summary>
    public string GameType { get; }

    public SyncroGameAttribute(string gameType)
    {
        if (string.IsNullOrWhiteSpace(gameType))
            throw new ArgumentException("gameType must not be null or whitespace.", nameof(gameType));
        GameType = gameType;
    }
}
