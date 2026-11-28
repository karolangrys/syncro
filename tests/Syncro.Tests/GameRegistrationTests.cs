using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Syncro.Contracts;
using Syncro.Example.Games;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Core;

namespace Syncro.Tests;

public class GameRegistrationTests
{
    [Fact]
    public void SyncroGameAttribute_SetsGameType()
    {
        var attr = new SyncroGameAttribute("arithmetic");
        Assert.Equal("arithmetic", attr.GameType);
    }

    [Fact]
    public void SyncroGameAttribute_ThrowsOnEmptyGameType()
    {
        Assert.Throws<ArgumentException>(() => new SyncroGameAttribute(""));
        Assert.Throws<ArgumentException>(() => new SyncroGameAttribute("   "));
    }

    [Fact]
    public void ArithmeticGame_HasAttribute()
    {
        var attr = typeof(ArithmeticGame).GetCustomAttribute<SyncroGameAttribute>();
        Assert.NotNull(attr);
        Assert.Equal("arithmetic", attr.GameType);
    }

    [Fact]
    public void AddSyncroGamesFromAssembly_RegistersArithmeticGame()
    {
        var services = new ServiceCollection();
        services.AddSyncroGamesFromAssembly(typeof(ArithmeticGame).Assembly);

        var provider = services.BuildServiceProvider();
        var runtimes = provider.GetServices<IGameLifecycle>().ToList();

        Assert.Contains(runtimes, r => r.GameType == "arithmetic");
    }

    [Fact]
    public void AddSyncroGamesFromAssembly_ThrowsOnDuplicatesAcrossAssemblies()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() =>
            services.AddSyncroGamesFromAssemblies(
                typeof(ArithmeticGame).Assembly,
                typeof(ArithmeticGame).Assembly));
    }

    [Fact]
    public void GameRuntimeRegistry_ThrowsOnDuplicateGameType()
    {
        var runtimes = new IGameLifecycle[] { new ArithmeticGame(), new ArithmeticGame() };
        Assert.Throws<InvalidOperationException>(() => new GameRuntimeRegistry(runtimes));
    }

    [Fact]
    public void GameRuntimeRegistry_GetRuntime_ReturnsRegistered()
    {
        var runtimes = new IGameLifecycle[] { new ArithmeticGame() };
        var registry = new GameRuntimeRegistry(runtimes);
        var runtime = registry.GetRuntime("arithmetic");
        Assert.NotNull(runtime);
        Assert.Equal("arithmetic", runtime.GameType);
    }

    [Fact]
    public void GameRuntimeRegistry_GetRuntime_ThrowsForUnknown()
    {
        var registry = new GameRuntimeRegistry(Enumerable.Empty<IGameLifecycle>());
        Assert.Throws<InvalidOperationException>(() => registry.GetRuntime("unknown"));
    }

    [Fact]
    public async Task ArithmeticGame_CreateInitialState_EnrollsLobbyPlayersImmediately()
    {
        var game = new ArithmeticGame();
        var players = new[]
        {
            new LobbyPlayer("host", "Alice", true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
            new LobbyPlayer("p2", "Bob", false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
        };

        var state = await game.CreateInitialStateAsync(Guid.NewGuid(), Guid.NewGuid(), "host", players);
        Assert.Equal("arithmetic", state.GameType);
        Assert.True(state.Data.TryGetProperty("phase", out var phase));
        Assert.Equal("countdown", phase.GetString());

        var pubView = game.RenderPublicView(state)!.Value;
        var leaderboard = pubView.GetProperty("leaderboard");
        Assert.Equal(2, leaderboard.GetArrayLength());
        Assert.Contains(leaderboard.EnumerateArray(), e => e.GetProperty("playerName").GetString() == "Alice");
        Assert.Contains(leaderboard.EnumerateArray(), e => e.GetProperty("playerName").GetString() == "Bob");
    }

    [Fact]
    public async Task ArithmeticGame_CorrectAnswer_AdvancesProblem_AndTimerCannotBeSpoofed()
    {
        var game = new ArithmeticGame();
        var gameId = Guid.NewGuid();
        var players = new[]
        {
            new LobbyPlayer("player1", "Player One", true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
        };
        var state = await game.CreateInitialStateAsync(gameId, Guid.NewGuid(), "player1", players);

        // Players CANNOT spoof timer names via ApplyActionAsync!
        var spoofAttempt = await game.ApplyActionAsync(state, "game_start", null, "player1");
        Assert.IsType<ActionResult.Rejected>(spoofAttempt);

        // Server timer advances phase via OnTimerExpiredAsync
        var started = await game.OnTimerExpiredAsync(state, "game_start");
        var playingState = Assert.IsType<ActionResult.Accepted>(started).NewState;

        var privateView = game.RenderPrivateView(playingState, "player1")!.Value;
        var a = privateView.GetProperty("operandA").GetInt32();
        var b = privateView.GetProperty("operandB").GetInt32();
        var op = privateView.GetProperty("operator").GetString()!;
        var answer = op switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => a * b,
            "/" => a / b,
            _ => throw new InvalidOperationException($"Unknown operator: {op}")
        };

        var result = await game.ApplyActionAsync(playingState, "ANSWER", answer.ToString(), "player1");
        var accepted = Assert.IsType<ActionResult.Accepted>(result);
        var updatedView = game.RenderPrivateView(accepted.NewState, "player1")!.Value;
        Assert.Equal(1, updatedView.GetProperty("correctAnswers").GetInt32());
    }
}
