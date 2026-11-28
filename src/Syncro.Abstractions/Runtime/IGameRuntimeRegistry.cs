namespace Syncro.Runtime.Abstractions;

public interface IGameRuntimeRegistry
{
    IGameLifecycle GetRuntime(string gameType);
    bool TryGetRuntime(string gameType, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IGameLifecycle? runtime);
    IReadOnlyList<string> SupportedGameTypes { get; }
}
