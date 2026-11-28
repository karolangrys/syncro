namespace Syncro.AspNetCore.SignalR;

public static class SyncroGroups
{
    public static string Player(string playerId) => $"player:{playerId}";
    public static string Lobby(Guid lobbyId) => lobbyId.ToString();
}
