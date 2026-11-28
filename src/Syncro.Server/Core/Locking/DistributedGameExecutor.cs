using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Locking;

namespace Syncro.Server.Core.Locking;

internal sealed class DistributedGameExecutor : IDistributedGameExecutor
{
    private readonly IOwnershipStore _ownershipStore;
    private readonly ILobbyLockProvider _lockProvider;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<DistributedGameExecutor> _logger;

    public DistributedGameExecutor(
        IOwnershipStore ownershipStore,
        ILobbyLockProvider lockProvider,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<DistributedGameExecutor> logger)
    {
        _ownershipStore = ownershipStore;
        _lockProvider = lockProvider;
        _optionsMonitor = options;
        _logger = logger;
    }

    public Task<T> ExecuteAsync<T>(
        Guid lobbyId,
        Func<CancellationToken, Task<T>> operation,
        Func<CancellationToken, Task<T>> onNotOwner,
        Func<CancellationToken, Task<T>> onLockTimeout,
        CancellationToken ct = default)
    {
        return ExecuteAsync(
            lobbyId,
            (operation, onNotOwner, onLockTimeout),
            (state, innerCt) => state.operation(innerCt),
            (state, innerCt) => state.onNotOwner(innerCt),
            (state, innerCt) => state.onLockTimeout(innerCt),
            ct);
    }

    public Task ExecuteAsync(
        Guid lobbyId,
        Func<CancellationToken, Task> operation,
        Func<CancellationToken, Task> onNotOwner,
        Func<CancellationToken, Task> onLockTimeout,
        CancellationToken ct = default) =>
        ExecuteAsync<VoidResult>(
            lobbyId,
            async innerCt => { await operation(innerCt).ConfigureAwait(false); return default; },
            async innerCt => { await onNotOwner(innerCt).ConfigureAwait(false); return default; },
            async innerCt => { await onLockTimeout(innerCt).ConfigureAwait(false); return default; },
            ct);

    public async Task<TResult> ExecuteAsync<TState, TResult>(
        Guid lobbyId,
        TState state,
        Func<TState, CancellationToken, Task<TResult>> operation,
        Func<TState, CancellationToken, Task<TResult>> onNotOwner,
        Func<TState, CancellationToken, Task<TResult>> onLockTimeout,
        CancellationToken ct = default)
    {
        var opts = _optionsMonitor.CurrentValue;

        // Acquire the local per-lobby SemaphoreSlim FIRST so concurrent requests on the same shard
        // serialize cleanly without stampeding Redis or letting ownership expire while queued.
        var lobbyLock = _lockProvider.GetLock(lobbyId);
        var acquired = false;
        try
        {
            acquired = await lobbyLock.WaitAsync(opts.LobbyLockTimeout, ct).ConfigureAwait(false);
            if (!acquired)
            {
                _logger.LogWarning("Failed to acquire lobby lock for {LobbyId} within {Timeout}", lobbyId, opts.LobbyLockTimeout);
                return await onLockTimeout(state, ct).ConfigureAwait(false);
            }

            var isOwner = await _ownershipStore.TryAcquireAsync(lobbyId, opts.InstanceId, opts.OwnershipTtl, ct).ConfigureAwait(false);
            if (!isOwner)
            {
                _logger.LogDebug("Ownership denied for lobby {LobbyId}", lobbyId);
                return await onNotOwner(state, ct).ConfigureAwait(false);
            }

            return await operation(state, ct).ConfigureAwait(false);
        }
        finally
        {
            if (acquired) lobbyLock.Release();
        }
    }

    private readonly record struct VoidResult();
}
