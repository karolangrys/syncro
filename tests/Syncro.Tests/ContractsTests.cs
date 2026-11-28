using System.Text.Json;
using Syncro.Contracts;
using Xunit;

namespace Syncro.Tests;

public class ContractsTests
{
    [Fact]
    public void CommandResult_SuccessValues()
    {
        var result = new CommandResult(true, SyncroReasonCode.Ok);
        Assert.True(result.Success);
        Assert.Equal(SyncroReasonCode.Ok, result.ReasonCode);
    }

    [Fact]
    public void ActionAck_Values()
    {
        var ack = new ActionAck(true, SyncroReasonCode.Ok, 5);
        Assert.True(ack.Accepted);
        Assert.Equal(5, ack.Revision);
    }

    [Fact]
    public void LobbyGamesSnapshot_EmptyGames()
    {
        var snapshot = new LobbyGamesSnapshot(Guid.NewGuid(), null, new List<LobbyGameInfo>());
        Assert.Null(snapshot.ActiveGame);
        Assert.Empty(snapshot.Games);
    }

    // The Lua scripts in RedisLobbyPlayerDirectory and RedisLobbyGameDirectory directly reference
    // JSON property names of these types. These tests ensure that adding [JsonPropertyName] attributes
    // doesn't silently break the Lua scripts without a compile error.
    [Fact]
    public void LobbyPlayer_JsonPropertyNames_MatchLuaScriptExpectations()
    {
        var player = new LobbyPlayer("p1", "Name", true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(player));
        var root = doc.RootElement;
        Assert.True(root.TryGetProperty("Role", out _), "Lua UpdatePlayerRoleScript expects JSON key 'Role'");
        Assert.True(root.TryGetProperty("IsHost", out _), "Lua UpdatePlayerHostScript expects JSON key 'IsHost'");
    }

    [Fact]
    public void ActiveLobbyGame_JsonPropertyNames_MatchLuaScriptExpectations()
    {
        var game = new ActiveLobbyGame(Guid.NewGuid(), "test", SyncroGameStatus.Running, 1);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(game));
        var root = doc.RootElement;
        Assert.True(root.TryGetProperty("GameId", out _), "Lua UpdateGameStatusScript expects JSON key 'GameId'");
        Assert.True(root.TryGetProperty("Status", out _), "Lua UpdateGameStatusScript expects JSON key 'Status'");
    }

    [Fact]
    public void LobbyGameInfo_JsonPropertyNames_MatchLuaScriptExpectations()
    {
        var info = new LobbyGameInfo(Guid.NewGuid(), "test", SyncroGameStatus.Running, DateTimeOffset.UtcNow);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(info));
        var root = doc.RootElement;
        Assert.True(root.TryGetProperty("Status", out _), "Lua UpdateGameStatusScript expects JSON key 'Status'");
    }
}
