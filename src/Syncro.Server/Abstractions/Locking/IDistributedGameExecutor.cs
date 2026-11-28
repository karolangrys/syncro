namespace Syncro.Server.Abstractions.Locking;

public interface IDistributedGameExecutor
{
    Task<T> ExecuteAsync<T>(
        Guid lobbyId,
        Func<CancellationToken, Task<T>> operation,
        Func<CancellationToken, Task<T>> onNotOwner,
        Func<CancellationToken, Task<T>> onLockTimeout,
        CancellationToken ct = default);

    Task ExecuteAsync(
        Guid lobbyId,
        Func<CancellationToken, Task> operation,
        Func<CancellationToken, Task> onNotOwner,
        Func<CancellationToken, Task> onLockTimeout,
        CancellationToken ct = default);

    Task<TResult> ExecuteAsync<TState, TResult>(
        Guid lobbyId,
        TState state,
        Func<TState, CancellationToken, Task<TResult>> operation,
        Func<TState, CancellationToken, Task<TResult>> onNotOwner,
        Func<TState, CancellationToken, Task<TResult>> onLockTimeout,
        CancellationToken ct = default);
}
