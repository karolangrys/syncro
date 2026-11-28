using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

namespace Syncro.Example.Games;

public sealed record ArithmeticConfig(string Difficulty = "easy", int DurationSeconds = 60);

public sealed record ArithmeticLeaderboardEntry(
    string PlayerId,
    string PlayerName,
    int CorrectAnswers,
    long? AvgAnswerTimeMs);

public sealed record ArithmeticPublicView(
    string Phase,
    int SecondsRemaining,
    IReadOnlyList<ArithmeticLeaderboardEntry> Leaderboard);

public sealed record ArithmeticPrivateView(
    string Phase,
    int? OperandA = null,
    string? Operator = null,
    int? OperandB = null,
    int CorrectAnswers = 0,
    int SecondsRemaining = 0);

public sealed record ArithmeticPlayerProgress(
    string PlayerName,
    int CurrentProblemIndex,
    int CorrectAnswers,
    long TotalAnswerTimeMs,
    long? LastAnswerTimestampMs);

public sealed record ArithmeticData(
    string Phase,
    string Difficulty,
    int DurationSeconds,
    long GameCreatedAtMs,
    long? GameStartedAtMs,
    Dictionary<string, ArithmeticPlayerProgress> Progress);

/// <summary>
/// Arithmetic race game built on <see cref="SyncroGame{TState, TConfig, TPublicView, TPrivateView}"/>.
/// All Playing lobby members are enrolled automatically at game start with their real display names,
/// and timer expirations are handled exclusively via <see cref="OnTimer"/> (immune to client spoofing).
/// </summary>
[SyncroGame("arithmetic")]
public sealed class ArithmeticGame : SyncroGame<ArithmeticData, ArithmeticConfig, ArithmeticPublicView, ArithmeticPrivateView>
{
    public override string GameType => "arithmetic";
    public override int MinPlayers => 1;
    public override int MaxPlayers => 16;
    public override bool SpectatingAllowed => true;

    private sealed record Problem(int OperandA, string Operator, int OperandB, int Answer);

    protected override ArithmeticData CreateInitialData(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        ArithmeticConfig config)
    {
        var progress = new Dictionary<string, ArithmeticPlayerProgress>(StringComparer.Ordinal);
        foreach (var player in players)
        {
            var displayName = !string.IsNullOrWhiteSpace(player.UserName) ? player.UserName! : player.PlayerId;
            progress[player.PlayerId] = new ArithmeticPlayerProgress(displayName, 0, 0, 0, null);
        }

        // Ensure host is present even in synthetic unit tests that pass an empty players list
        if (progress.Count == 0 && !string.IsNullOrWhiteSpace(hostPlayerId))
        {
            progress[hostPlayerId] = new ArithmeticPlayerProgress(hostPlayerId, 0, 0, 0, null);
        }

        var difficulty = (config.Difficulty ?? "easy").ToLowerInvariant() switch
        {
            "medium" => "medium",
            "hard"   => "hard",
            _        => "easy",
        };

        return new ArithmeticData(
            Phase: "countdown",
            Difficulty: difficulty,
            DurationSeconds: Math.Clamp(config.DurationSeconds, 5, 600),
            GameCreatedAtMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            GameStartedAtMs: null,
            Progress: progress);
    }

    protected override SyncroMoveResult ApplyMove(
        GameState envelope,
        ArithmeticData state,
        string actionType,
        string? payload,
        string playerId)
    {
        return (actionType, state.Phase) switch
        {
            // Kept as an idempotent fallback in case a client explicitly invokes JOIN_GAME during countdown
            ("JOIN_GAME", "countdown") => HandleJoinGame(state, playerId),
            ("ANSWER", "playing")      => HandleAnswer(envelope.GameId, state, playerId, payload),
            _ => Reject("INVALID_ACTION", $"Action '{actionType}' is not valid in phase '{state.Phase}'."),
        };
    }

    protected override SyncroMoveResult OnTimer(GameState envelope, ArithmeticData state, string timerName)
    {
        return (timerName, state.Phase) switch
        {
            ("game_start", "countdown") => Accept(state with
            {
                Phase = "playing",
                GameStartedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            }),
            ("game_end", "playing") => Finish(state with { Phase = "finished" }),
            _ => Reject("IGNORED_TIMER", $"Timer '{timerName}' ignored in phase '{state.Phase}'."),
        };
    }

    protected override IReadOnlyDictionary<string, TimeSpan?> GetTimers(GameState envelope, ArithmeticData state)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return state.Phase switch
        {
            "countdown" => new Dictionary<string, TimeSpan?>
            {
                ["game_start"] = TimeSpan.FromMilliseconds(Math.Max(1, 3000 - (now - state.GameCreatedAtMs))),
            },
            "playing" when state.GameStartedAtMs.HasValue => new Dictionary<string, TimeSpan?>
            {
                ["game_end"] = TimeSpan.FromMilliseconds(Math.Max(1, (long)state.DurationSeconds * 1000 - (now - state.GameStartedAtMs.Value))),
            },
            _ => new Dictionary<string, TimeSpan?>(),
        };
    }

    protected override ArithmeticPublicView CreatePublicView(GameState envelope, ArithmeticData state)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var leaderboard = state.Progress
            .Select(kvp => new ArithmeticLeaderboardEntry(
                PlayerId: kvp.Key,
                PlayerName: kvp.Value.PlayerName,
                CorrectAnswers: kvp.Value.CorrectAnswers,
                AvgAnswerTimeMs: kvp.Value.CorrectAnswers > 0
                    ? kvp.Value.TotalAnswerTimeMs / kvp.Value.CorrectAnswers
                    : null))
            .OrderByDescending(x => x.CorrectAnswers)
            .ThenBy(x => x.AvgAnswerTimeMs ?? long.MaxValue)
            .ToList();

        return new ArithmeticPublicView(
            Phase: state.Phase,
            SecondsRemaining: SecondsRemaining(state, now),
            Leaderboard: leaderboard);
    }

    protected override ArithmeticPrivateView CreatePrivateView(GameState envelope, ArithmeticData state, string playerId)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!state.Progress.TryGetValue(playerId, out var progress))
            return new ArithmeticPrivateView(Phase: "waiting", SecondsRemaining: SecondsRemaining(state, now));

        var problem = GenerateProblem(envelope.GameId, progress.CurrentProblemIndex, state.Difficulty);
        return new ArithmeticPrivateView(
            Phase: state.Phase,
            OperandA: problem.OperandA,
            Operator: problem.Operator,
            OperandB: problem.OperandB,
            CorrectAnswers: progress.CorrectAnswers,
            SecondsRemaining: SecondsRemaining(state, now));
    }

    private SyncroMoveResult HandleJoinGame(ArithmeticData data, string playerId)
    {
        if (data.Progress.ContainsKey(playerId))
            return Accept(data, affectedPlayers: [playerId]);

        var next = new Dictionary<string, ArithmeticPlayerProgress>(data.Progress, StringComparer.Ordinal)
        {
            [playerId] = new ArithmeticPlayerProgress(playerId, 0, 0, 0, null),
        };
        return Accept(data with { Progress = next }, affectedPlayers: [playerId]);
    }

    private SyncroMoveResult HandleAnswer(Guid gameId, ArithmeticData data, string playerId, string? payload)
    {
        if (!data.Progress.TryGetValue(playerId, out var progress))
            return Reject("NOT_ENROLLED", "You are not an active participant in this match.");

        if (!int.TryParse(payload?.Trim(), out var guess))
            return Reject("INVALID_NUMBER", "Answer must be an integer.");

        var problem = GenerateProblem(gameId, progress.CurrentProblemIndex, data.Difficulty);
        if (guess != problem.Answer)
            return Reject("WRONG_ANSWER", "Incorrect answer — try again!");

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var elapsed = progress.LastAnswerTimestampMs.HasValue
            ? Math.Max(0, now - progress.LastAnswerTimestampMs.Value)
            : Math.Max(0, now - (data.GameStartedAtMs ?? now));

        var updated = progress with
        {
            CurrentProblemIndex = progress.CurrentProblemIndex + 1,
            CorrectAnswers = progress.CorrectAnswers + 1,
            TotalAnswerTimeMs = progress.TotalAnswerTimeMs + elapsed,
            LastAnswerTimestampMs = now,
        };

        var newProgress = new Dictionary<string, ArithmeticPlayerProgress>(data.Progress, StringComparer.Ordinal)
        {
            [playerId] = updated,
        };

        return Accept(data with { Progress = newProgress }, affectedPlayers: [playerId]);
    }

    // Cross-process deterministic seed (independent of randomized .NET string/Guid HashCode)
    private static Problem GenerateProblem(Guid gameId, int index, string difficulty)
    {
        Span<byte> input = stackalloc byte[20];
        gameId.TryWriteBytes(input[..16]);
        BinaryPrimitives.WriteInt32LittleEndian(input[16..], index);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(input, hash);
        var seed = BinaryPrimitives.ReadInt32LittleEndian(hash[..4]);

        var rng = new Random(seed);
        return difficulty switch
        {
            "medium" => GenerateMediumProblem(rng),
            "hard"   => GenerateHardProblem(rng),
            _        => GenerateEasyProblem(rng),
        };
    }

    private static Problem GenerateEasyProblem(Random rng)
    {
        var op = rng.Next(0, 2) == 0 ? "+" : "-";
        int a = rng.Next(1, 101), b = rng.Next(1, 101);
        if (op == "-" && a < b) (a, b) = (b, a);
        return new Problem(a, op, b, op == "+" ? a + b : a - b);
    }

    private static Problem GenerateMediumProblem(Random rng) =>
        rng.Next(0, 4) switch { 0 => Plus(rng, 100), 1 => Minus(rng, 100), 2 => Multiply(rng, 20), _ => Divide(rng, 20) };

    private static Problem GenerateHardProblem(Random rng) =>
        rng.Next(0, 4) switch { 0 => Plus(rng, 200), 1 => Minus(rng, 200), 2 => Multiply(rng, 30), _ => Divide(rng, 30) };

    private static Problem Plus(Random rng, int max)
    {
        int a = rng.Next(1, max + 1), b = rng.Next(1, max + 1);
        return new Problem(a, "+", b, a + b);
    }

    private static Problem Minus(Random rng, int max)
    {
        int a = rng.Next(1, max + 1), b = rng.Next(1, max + 1);
        if (a < b) (a, b) = (b, a);
        return new Problem(a, "-", b, a - b);
    }

    private static Problem Multiply(Random rng, int max)
    {
        int a = rng.Next(1, max + 1), b = rng.Next(1, max + 1);
        return new Problem(a, "*", b, a * b);
    }

    private static Problem Divide(Random rng, int max)
    {
        int result = rng.Next(1, max + 1);
        int divisor = rng.Next(1, max + 1);
        return new Problem(result * divisor, "/", divisor, result);
    }

    private static int SecondsRemaining(ArithmeticData data, long nowMs) =>
        data.Phase switch
        {
            "countdown" =>
                (int)Math.Max(0, Math.Ceiling((3000.0 - (nowMs - data.GameCreatedAtMs)) / 1000.0)),
            "playing" when data.GameStartedAtMs.HasValue =>
                (int)Math.Max(0, Math.Ceiling(((long)data.DurationSeconds * 1000 - (nowMs - data.GameStartedAtMs.Value)) / 1000.0)),
            _ => 0,
        };
}
