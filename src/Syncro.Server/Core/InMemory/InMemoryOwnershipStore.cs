using System.Collections.Concurrent;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Core.Cleanup;

namespace Syncro.Server.Core.InMemory;

public sealed class InMemoryOwnershipStore : IOwnershipStore, IStaleEntryCleanable
{
    private readonly record struct Lease(string InstanceId, DateTimeOffset ExpiresAt);

    private readonly ConcurrentDictionary<Guid, Lease> _owners = new();
    private readonly TimeProvider _timeProvider;

    public InMemoryOwnershipStore() : this(TimeProvider.System) { }

    public InMemoryOwnershipStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Task<bool> TryAcquireAsync(Guid lobbyId, string instanceId, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = _timeProvider.GetUtcNow();
        var newLease = new Lease(instanceId, now.Add(ttl));

        while (true)
        {
            if (_owners.TryGetValue(lobbyId, out var existing))
            {
                if (existing.ExpiresAt > now && !string.Equals(existing.InstanceId, instanceId, StringComparison.Ordinal))
                    return Task.FromResult(false);

                if (_owners.TryUpdate(lobbyId, newLease, existing))
                    return Task.FromResult(true);
            }
            else
            {
                if (_owners.TryAdd(lobbyId, newLease))
                    return Task.FromResult(true);
            }
        }
    }

    public Task<string?> GetOwnerAsync(Guid lobbyId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_owners.TryGetValue(lobbyId, out var existing))
        {
            if (existing.ExpiresAt > _timeProvider.GetUtcNow())
                return Task.FromResult<string?>(existing.InstanceId);

            _owners.TryRemove(KeyValuePair.Create(lobbyId, existing));
        }
        return Task.FromResult<string?>(null);
    }

    public async Task<bool> IsOwnerAsync(Guid lobbyId, string instanceId, CancellationToken ct = default)
    {
        var owner = await GetOwnerAsync(lobbyId, ct).ConfigureAwait(false);
        return string.Equals(owner, instanceId, StringComparison.Ordinal);
    }

    public Task ReleaseAsync(Guid lobbyId, string instanceId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_owners.TryGetValue(lobbyId, out var existing) &&
            string.Equals(existing.InstanceId, instanceId, StringComparison.Ordinal))
        {
            _owners.TryRemove(KeyValuePair.Create(lobbyId, existing));
        }
        return Task.CompletedTask;
    }

    public int RemoveStaleEntries(TimeSpan maxAge)
    {
        var now = _timeProvider.GetUtcNow();
        var removed = 0;
        foreach (var kvp in _owners)
        {
            if (kvp.Value.ExpiresAt <= now && _owners.TryRemove(kvp))
                removed++;
        }
        return removed;
    }
}
