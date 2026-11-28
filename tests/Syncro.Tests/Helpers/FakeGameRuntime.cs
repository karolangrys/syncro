using System.Text.Json;
using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

namespace Syncro.Tests.Helpers;

public class FakeGameRuntime : ITimedGame, IPublicViewRenderer, IPrivateViewRenderer
{
    public string GameType { get; init; } = "fake";
    public int MinPlayers { get; init; } = 1;
    public int MaxPlayers { get; init; } = 10;
    public bool SpectatingAllowed { get; init; } = false;

    public Func<GameState, ActionResult>? ApplyResultFactory { get; set; }
    public Exception? ApplyThrows { get; set; }
    public Exception? CreateThrows { get; set; }
    public TimeSpan? TimerDelay { get; set; } = null;
    public JsonElement? PublicView { get; set; } = JsonSerializer.SerializeToElement(new { state = "public" });
    public JsonElement? PrivateView { get; set; } = JsonSerializer.SerializeToElement(new { state = "private" });

    public Task<GameState> CreateInitialStateAsync(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        string? config = null,
        CancellationToken cancellationToken = default)
    {
        if (CreateThrows is not null) throw CreateThrows;
        var state = new GameState(gameId, lobbyId, GameType, SyncroGameStatus.Running, 1, JsonDocument.Parse("{}").RootElement.Clone());
        return Task.FromResult(state);
    }

    public Task<ActionResult> ApplyActionAsync(
        GameState current,
        string actionType,
        string? payload,
        string playerId,
        CancellationToken cancellationToken = default)
    {
        if (ApplyThrows is not null) throw ApplyThrows;

        if (ApplyResultFactory is not null)
            return Task.FromResult(ApplyResultFactory(current));

        var newState = current with { Revision = current.Revision + 1 };
        return Task.FromResult<ActionResult>(new ActionResult.Accepted(newState));
    }

    public Task<ActionResult> OnTimerExpiredAsync(
        GameState current,
        string timerName,
        CancellationToken cancellationToken = default)
    {
        if (ApplyThrows is not null) throw ApplyThrows;

        if (ApplyResultFactory is not null)
            return Task.FromResult(ApplyResultFactory(current));

        var newState = current with { Revision = current.Revision + 1 };
        return Task.FromResult<ActionResult>(new ActionResult.Accepted(newState));
    }

    public JsonElement? RenderPublicView(GameState state) => PublicView;

    public JsonElement? RenderPrivateView(GameState state, string playerId) => PrivateView;

    public IReadOnlyDictionary<string, TimeSpan?> GetGameTimers(GameState state)
    {
        if (TimerDelay.HasValue)
            return new Dictionary<string, TimeSpan?> { ["fake_timer"] = TimerDelay.Value };
        return new Dictionary<string, TimeSpan?>();
    }
}
