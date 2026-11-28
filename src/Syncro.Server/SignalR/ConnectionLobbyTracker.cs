using System.Collections.Concurrent;

namespace Syncro.AspNetCore.SignalR;

internal sealed class ConnectionLobbyTracker : IConnectionLobbyTracker
{
    private readonly record struct TrackedConnection(Guid LobbyId, string PlayerId);

    private readonly ConcurrentDictionary<string, TrackedConnection> _connections = new(StringComparer.Ordinal);

    public void Set(string connectionId, Guid lobbyId, string playerId = "")
        => _connections[connectionId] = new TrackedConnection(lobbyId, playerId);

    public bool TryRemove(string connectionId, out Guid lobbyId, out string playerId)
    {
        if (_connections.TryRemove(connectionId, out var entry))
        {
            lobbyId = entry.LobbyId;
            playerId = entry.PlayerId;
            return true;
        }
        lobbyId = default;
        playerId = string.Empty;
        return false;
    }

    public bool TryRemove(string connectionId, out Guid lobbyId)
        => TryRemove(connectionId, out lobbyId, out _);

    public Guid? Get(string connectionId)
        => _connections.TryGetValue(connectionId, out var entry) ? entry.LobbyId : null;

    public bool HasActiveConnections(Guid lobbyId, string playerId)
    {
        foreach (var (_, entry) in _connections)
        {
            if (entry.LobbyId == lobbyId && string.Equals(entry.PlayerId, playerId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public IReadOnlyList<string> RemovePlayerConnections(Guid lobbyId, string playerId)
    {
        var removed = new List<string>();
        foreach (var (connId, entry) in _connections)
        {
            if (entry.LobbyId == lobbyId &&
                string.Equals(entry.PlayerId, playerId, StringComparison.Ordinal) &&
                _connections.TryRemove(connId, out _))
            {
                removed.Add(connId);
            }
        }
        return removed;
    }

    public IReadOnlyCollection<Guid> GetActiveLobbies()
    {
        var set = new HashSet<Guid>();
        foreach (var (_, entry) in _connections)
            set.Add(entry.LobbyId);
        return set;
    }
}
