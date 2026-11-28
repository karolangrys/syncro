using Syncro.Contracts;

namespace Syncro.Persistence.Redis;

public static class RedisKeys
{
    public const string InviteCodePrefix = "syncro:invite:";
    public const string KnownShards = "syncro:shards:known";

    // Hash tags {lobbyId}/{gameId} ensure all keys for the same entity hash to the same Redis Cluster slot.
    public static string LobbyServer(Guid lobbyId) => $"syncro:{{{lobbyId}}}:server";
    public static string LobbyServerId(Guid lobbyId) => $"syncro:{{{lobbyId}}}:serverid";
    public static string LobbyHost(Guid lobbyId) => $"syncro:{{{lobbyId}}}:host";
    public static string LobbyInvite(Guid lobbyId) => $"syncro:{{{lobbyId}}}:invite";
    public static string LobbyGames(Guid lobbyId) => $"syncro:{{{lobbyId}}}:games";
    public static string LobbyActive(Guid lobbyId) => $"syncro:{{{lobbyId}}}:active";
    public static string InviteCode(string code) => $"{InviteCodePrefix}{code}";
    public static string GameState(Guid gameId) => $"syncro:{{{gameId}}}:state";
    public static string GameEvents(Guid gameId) => $"syncro:{{{gameId}}}:events";
    public static string LobbyOwner(Guid lobbyId) => $"syncro:{{{lobbyId}}}:owner";
    public static string LobbyPlayers(Guid lobbyId)      => $"syncro:{{{lobbyId}}}:players";
    public static string LobbyPlayersOrder(Guid lobbyId) => $"syncro:{{{lobbyId}}}:players:order";
    public static string LobbyBans(Guid lobbyId)         => $"syncro:{{{lobbyId}}}:bans";
    public static string ShardHeartbeat(string shardId)  => $"syncro:shard:{shardId}:heartbeat";

    internal static class LuaFields
    {
        public const string Revision = nameof(Runtime.Abstractions.GameState.Revision);
        public const string Role     = nameof(LobbyPlayer.Role);
        public const string IsHost   = nameof(LobbyPlayer.IsHost);
        public const string IsReady  = nameof(LobbyPlayer.IsReady);
        public const string GameId   = nameof(ActiveLobbyGame.GameId);
        public const string Status   = nameof(ActiveLobbyGame.Status);
    }
}
