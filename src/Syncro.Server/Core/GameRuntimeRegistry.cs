using Syncro.Runtime.Abstractions;

namespace Syncro.Server.Core;

internal sealed class GameRuntimeRegistry : IGameRuntimeRegistry
{
    private readonly Dictionary<string, IGameLifecycle> _runtimes;

    public GameRuntimeRegistry(IEnumerable<IGameLifecycle> runtimes)
    {
        var dict = new Dictionary<string, IGameLifecycle>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new List<string>();

        foreach (var runtime in runtimes)
        {
            if (!dict.TryAdd(runtime.GameType, runtime))
            {
                duplicates.Add(
                    $"'{runtime.GameType}': {dict[runtime.GameType].GetType().FullName} vs {runtime.GetType().FullName}");
            }
        }

        if (duplicates.Count > 0)
            throw new InvalidOperationException(
                $"Duplicate game types detected:{Environment.NewLine}{string.Join(Environment.NewLine, duplicates)}");

        _runtimes = dict;
        SupportedGameTypes = [.. dict.Keys];
    }

    public IGameLifecycle GetRuntime(string gameType)
    {
        if (_runtimes.TryGetValue(gameType, out var runtime))
            return runtime;
        throw new InvalidOperationException($"No runtime registered for game type '{gameType}'");
    }

    public bool TryGetRuntime(string gameType, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IGameLifecycle? runtime) =>
        _runtimes.TryGetValue(gameType, out runtime);

    public IReadOnlyList<string> SupportedGameTypes { get; }
}
