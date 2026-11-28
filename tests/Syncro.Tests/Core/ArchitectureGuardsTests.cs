using System.Reflection;
using Syncro.Server.Core.Handlers.Pipeline;
using Syncro.Server.Core.Services;

namespace Syncro.Tests.Core;

public class ArchitectureGuardsTests
{
    [Fact]
    public void GameCompletionOrchestrator_ShouldNotDependOnIGameTimerExecutor()
    {
        var completionType = typeof(GameCompletionOrchestrator);

        var ctorParams = completionType
            .GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(c => c.GetParameters())
            .Select(p => p.ParameterType)
            .ToArray();

        Assert.DoesNotContain(ctorParams, t =>
            t is { Name: "IGameTimerExecutor", Namespace: "Syncro.Server.Core.Timers" });

        Assert.Contains(ctorParams, t =>
            t is { Name: "IGameTimerService", Namespace: "Syncro.Server.Core.Timers" });
    }
}