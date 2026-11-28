namespace Syncro.AspNetCore.SignalR;

public interface IConnectionLobbyTracker
{
    void Set(string connectionId, Guid lobbyId, string playerId = "");
    bool TryRemove(string connectionId, out Guid lobbyId, out string playerId);
    bool TryRemove(string connectionId, out Guid lobbyId);
    Guid? Get(string connectionId);
    bool HasActiveConnections(Guid lobbyId, string playerId);
    IReadOnlyList<string> RemovePlayerConnections(Guid lobbyId, string playerId);
    IReadOnlyCollection<Guid> GetActiveLobbies();
}
