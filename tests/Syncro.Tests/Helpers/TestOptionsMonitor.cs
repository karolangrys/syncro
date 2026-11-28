using Microsoft.Extensions.Options;

namespace Syncro.Tests.Helpers;

internal sealed class TestOptionsMonitor<T> : IOptionsMonitor<T>
{
    public TestOptionsMonitor(T currentValue) => CurrentValue = currentValue;
    public T CurrentValue { get; }
    public T Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

internal static class TestOptions
{
    public static IOptionsMonitor<T> Monitor<T>(T value) => new TestOptionsMonitor<T>(value);
}
