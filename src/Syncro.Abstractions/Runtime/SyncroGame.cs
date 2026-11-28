using System.Collections.Concurrent;
using System.Text.Json;
using Syncro.Contracts;

namespace Syncro.Runtime.Abstractions;

/// <summary>
/// Strongly-typed base class for Syncro games that eliminates manual <see cref="JsonElement"/>
/// serialization, envelope copying, and repeated per-player deserialization across view renderers.
/// </summary>
public abstract class SyncroGame<TState, TConfig, TPublicView, TPrivateView> :
    ITimedGame,
    IPublicViewRenderer,
    IPrivateViewRenderer
    where TState : class
    where TConfig : class
{
    private static readonly IReadOnlyDictionary<string, TimeSpan?> EmptyTimers =
        new Dictionary<string, TimeSpan?>();

    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    // Short-lived bounded cache keyed by (GameId, Revision) so ApplyAction -> GetGameTimers ->
    // RenderPublicView -> RenderPrivateView (×N players) deserializes TState zero extra times.
    private readonly ConcurrentDictionary<(Guid GameId, long Revision), TState> _stateCache = new();
    private readonly ConcurrentQueue<(Guid GameId, long Revision)> _cacheOrder = new();
    private const int MaxCachedStates = 256;

    public abstract string GameType { get; }
    public virtual int MinPlayers => 1;
    public virtual int MaxPlayers => 16;
    public virtual bool SpectatingAllowed => true;

    protected virtual TConfig CreateDefaultConfig() =>
        JsonSerializer.Deserialize<TConfig>("{}", JsonOptions)
        ?? Activator.CreateInstance<TConfig>();

    protected abstract TState CreateInitialData(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        TConfig config);

    protected abstract SyncroMoveResult ApplyMove(
        GameState envelope,
        TState state,
        string actionType,
        string? payload,
        string playerId);

    protected virtual SyncroMoveResult OnTimer(
        GameState envelope,
        TState state,
        string timerName)
        => Reject("UNKNOWN_TIMER", $"Unhandled timer '{timerName}'");

    protected virtual IReadOnlyDictionary<string, TimeSpan?> GetTimers(GameState envelope, TState state)
        => EmptyTimers;

    protected abstract TPublicView? CreatePublicView(GameState envelope, TState state);

    protected virtual TPrivateView? CreatePrivateView(GameState envelope, TState state, string playerId)
        => default;

    // ─── Helper builders for subclasses ──────────────────────────────────────

    protected static SyncroMoveResult Accept(
        TState newState,
        IReadOnlyList<GameEvent>? events = null,
        IReadOnlyList<string>? affectedPlayers = null)
        => new SyncroMoveResult.Transition(newState, SyncroGameStatus.Running, events ?? Array.Empty<GameEvent>(), affectedPlayers);

    protected static SyncroMoveResult Finish(
        TState finalState,
        IReadOnlyList<GameEvent>? events = null)
        => new SyncroMoveResult.Transition(finalState, SyncroGameStatus.Finished, events ?? Array.Empty<GameEvent>(), null);

    protected static SyncroMoveResult Abort(
        TState finalState,
        IReadOnlyList<GameEvent>? events = null)
        => new SyncroMoveResult.Transition(finalState, SyncroGameStatus.Aborted, events ?? Array.Empty<GameEvent>(), null);

    protected static SyncroMoveResult Reject(
        string errorCode,
        string? message = null,
        SyncroReasonCode? reason = null)
        => new SyncroMoveResult.Rejected(reason ?? SyncroReasonCode.InvalidRequest, errorCode, message);

    protected static TPayload? DeserializePayload<TPayload>(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return default;
        try
        {
            return JsonSerializer.Deserialize<TPayload>(payload, JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    // ─── IGameLifecycle / ITimedGame / ViewRenderers ─────────────────────────

    public Task<GameState> CreateInitialStateAsync(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        string? config = null,
        CancellationToken cancellationToken = default)
    {
        TConfig parsedConfig;
        if (string.IsNullOrWhiteSpace(config))
        {
            parsedConfig = CreateDefaultConfig();
        }
        else
        {
            try
            {
                parsedConfig = JsonSerializer.Deserialize<TConfig>(config, JsonOptions) ?? CreateDefaultConfig();
            }
            catch (JsonException)
            {
                parsedConfig = CreateDefaultConfig();
            }
        }

        var playingPlayers = players.Where(p => p.Role == LobbyPlayerRole.Playing).ToList();
        var data = CreateInitialData(gameId, lobbyId, hostPlayerId, playingPlayers, parsedConfig);
        var state = new GameState(
            GameId: gameId,
            LobbyId: lobbyId,
            GameType: GameType,
            Status: SyncroGameStatus.Running,
            Revision: 0,
            Data: JsonSerializer.SerializeToElement(data, JsonOptions));

        CacheState(gameId, 0, data);
        return Task.FromResult(state);
    }

    public Task<ActionResult> ApplyActionAsync(
        GameState current,
        string actionType,
        string? payload,
        string playerId,
        CancellationToken cancellationToken = default)
    {
        var state = GetOrDeserializeState(current);
        var moveResult = ApplyMove(current, state, actionType, payload, playerId);
        return Task.FromResult(ToActionResult(current, moveResult));
    }

    public Task<ActionResult> OnTimerExpiredAsync(
        GameState current,
        string timerName,
        CancellationToken cancellationToken = default)
    {
        var state = GetOrDeserializeState(current);
        var moveResult = OnTimer(current, state, timerName);
        return Task.FromResult(ToActionResult(current, moveResult));
    }

    public IReadOnlyDictionary<string, TimeSpan?> GetGameTimers(GameState state)
    {
        var typed = GetOrDeserializeState(state);
        return GetTimers(state, typed);
    }

    public JsonElement? RenderPublicView(GameState state)
    {
        var typed = GetOrDeserializeState(state);
        var view = CreatePublicView(state, typed);
        return view is null ? null : JsonSerializer.SerializeToElement(view, JsonOptions);
    }

    public JsonElement? RenderPrivateView(GameState state, string playerId)
    {
        var typed = GetOrDeserializeState(state);
        var view = CreatePrivateView(state, typed, playerId);
        return view is null ? null : JsonSerializer.SerializeToElement(view, JsonOptions);
    }

    private ActionResult ToActionResult(GameState current, SyncroMoveResult moveResult)
    {
        if (moveResult is SyncroMoveResult.Rejected rej)
            return new ActionResult.Rejected(rej.Reason, rej.ErrorCode, rej.Message);

        var tr = (SyncroMoveResult.Transition)moveResult;
        var nextRevision = current.Revision + 1;
        var nextEnvelope = current with
        {
            Status = tr.Status,
            Revision = nextRevision,
            Data = JsonSerializer.SerializeToElement(tr.NewState, JsonOptions),
        };
        CacheState(current.GameId, nextRevision, tr.NewState);
        return new ActionResult.Accepted(nextEnvelope, tr.Events, tr.AffectedPlayers);
    }

    private TState GetOrDeserializeState(GameState state)
    {
        if (_stateCache.TryGetValue((state.GameId, state.Revision), out var cached))
            return cached;

        var deserialized = state.Data.Deserialize<TState>(JsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize state for game {state.GameId} ({GameType}).");
        CacheState(state.GameId, state.Revision, deserialized);
        return deserialized;
    }

    private void CacheState(Guid gameId, long revision, TState data)
    {
        var key = (gameId, revision);
        if (_stateCache.TryAdd(key, data))
        {
            _cacheOrder.Enqueue(key);
            while (_stateCache.Count > MaxCachedStates && _cacheOrder.TryDequeue(out var oldest))
            {
                _stateCache.TryRemove(oldest, out _);
            }
        }
        else
        {
            _stateCache[key] = data;
        }
    }

    public abstract record SyncroMoveResult
    {
        private SyncroMoveResult() { }

        public sealed record Transition(
            TState NewState,
            SyncroGameStatus Status,
            IReadOnlyList<GameEvent> Events,
            IReadOnlyList<string>? AffectedPlayers) : SyncroMoveResult;

        public sealed record Rejected(
            SyncroReasonCode Reason,
            string? ErrorCode,
            string? Message) : SyncroMoveResult;
    }
}
