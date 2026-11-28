using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Syncro.Contracts;
using Syncro.Persistence;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime;
using Syncro.Runtime.Abstractions;
using Syncro.Server;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Broadcasting;
using Syncro.Server.Abstractions.Services;
using Syncro.Server.Core;
using Syncro.Server.Core.Authorization;
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Handlers.Pipeline;
using Syncro.Server.Core.InMemory;
using Syncro.Server.Core.Locking;
using Syncro.Server.Core.Services;
using Syncro.Server.Core.Timers;
using Syncro.Tests.Helpers;

namespace Syncro.Tests;

public class GameServiceTests
{
    private readonly Mock<ILobbyDirectory> _lobbyDir = new();
    private readonly Mock<ILobbyHostStore> _hostStore = new();
    private readonly Mock<ILobbyPlayerDirectory> _playerDir = new();
    private readonly Mock<ILobbyGameDirectory> _gameDir = new();
    private readonly Mock<IGameStateStore> _stateStore;
    private readonly Mock<IOwnershipStore> _ownership = new();
    private readonly Mock<IGameTimerExecutor> _timerExecutor = new();
    private readonly Mock<IGameTimerService> _timerService = new();
    private readonly FakeBroadcaster _broadcaster = new();

    private readonly Guid _lobbyId = Guid.NewGuid();
    private readonly Guid _gameId = Guid.NewGuid();
    private const string HostId = "host-player";

    public GameServiceTests()
    {
        _stateStore = new Mock<IGameStateStore>();
        _stateStore.Setup(s => s.SaveAsync(It.IsAny<GameState>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var defaultPlayer = new LobbyPlayer(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow);
        // Default: returns host as Playing player (overridden in specific tests via SetupPlayers)
        _playerDir.Setup(d => d.GetPlayersAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([defaultPlayer]);
        _playerDir.Setup(d => d.GetPlayerAsync(It.IsAny<Guid>(), HostId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(defaultPlayer);
    }

    private GameCommandService CreateService(FakeGameRuntime? runtime = null, SyncroOptions? options = null)
    {
        var rt = runtime ?? new FakeGameRuntime();
        var registry = new GameRuntimeRegistry([rt]);
        var opts = TestOptions.Monitor(options ?? new SyncroOptions { OwnershipTtl = TimeSpan.FromSeconds(60) });
        var rateLimiter = new InMemoryActionRateLimiter(opts);
        var publisher = new GameStatePublisher(_playerDir.Object, (IGameStateBroadcaster)_broadcaster, NullLogger<GameStatePublisher>.Instance);

        var executor = new DistributedGameExecutor(
            _ownership.Object,
            new LobbyLockProvider(),
            opts,
            NullLogger<DistributedGameExecutor>.Instance);

        var authService = new GameAuthorizationService(_hostStore.Object, _playerDir.Object);

        var ttlTracker    = new InMemoryTtlRefreshTracker();
        var finalization  = new GameFinalizationService(_playerDir.Object, _gameDir.Object, _stateStore.Object, _broadcaster, ttlTracker, opts, NullLogger<GameFinalizationService>.Instance);

        IGameLifecycleHandler[] lifecycleHandlers = [];
        var completionOrchestrator = new GameCompletionOrchestrator(_timerService.Object, finalization, lifecycleHandlers, _broadcaster, NullLogger<GameCompletionOrchestrator>.Instance);
        var postActionPublisher = new PostActionPublisher(publisher, _broadcaster, _broadcaster, NullLogger<PostActionPublisher>.Instance, finalization);
        var eventStore = Mock.Of<IGameEventStore>();
        var postApplySteps = new IPostApplyStep[]
        {
            new EventAppendStep(eventStore, opts),
            new ActiveGameSyncStep(_gameDir.Object, opts),
            new TtlRefreshStep(ttlTracker, _lobbyDir.Object, opts),
            new TimerRescheduleStep(_timerExecutor.Object),
            new CompletionDetectStep(completionOrchestrator, NullLogger<CompletionDetectStep>.Instance),
        };
        var actionApplier = new GameActionApplier(registry, _stateStore.Object, postApplySteps, opts, NullLogger<GameActionApplier>.Instance);
        var creationValidator = new GameCreationValidator(_gameDir.Object, _playerDir.Object);
        var stateFactory = new GameStateFactory(opts, NullLogger<GameStateFactory>.Instance);
        var registrar = new GameRegistrar(_stateStore.Object, _gameDir.Object, _lobbyDir.Object, opts, NullLogger<GameRegistrar>.Instance);
        var startHandler  = new StartGameHandler(registry, creationValidator, stateFactory, registrar, publisher, _broadcaster, _timerExecutor.Object, executor, _gameDir.Object, opts, NullLogger<StartGameHandler>.Instance);
        var sendHandler   = new SendActionHandler(_stateStore.Object, actionApplier, executor, postActionPublisher, opts, NullLogger<SendActionHandler>.Instance);
        var abortHandler  = new AbortGameHandler(_gameDir.Object, completionOrchestrator, executor, opts, NullLogger<AbortGameHandler>.Instance);

        var startDecorator = new StartGameAuthDecorator(startHandler, authService, NullLogger<StartGameAuthDecorator>.Instance);
        var sendDecorator  = new SendActionAuthDecorator(sendHandler, authService, rateLimiter, opts, NullLogger<SendActionAuthDecorator>.Instance);
        var abortDecorator = new AbortGameAuthDecorator(abortHandler, authService, NullLogger<AbortGameAuthDecorator>.Instance);

        return new GameCommandService(startDecorator, sendDecorator, abortDecorator);
    }

    private GameState MakeState(long revision = 1, SyncroGameStatus? status = null) =>
        new(_gameId, _lobbyId, "fake", status ?? SyncroGameStatus.Running, revision,
            System.Text.Json.JsonDocument.Parse("{}").RootElement);

    private LobbyGamesSnapshot EmptySnapshot() =>
        new(_lobbyId, null, Array.Empty<LobbyGameInfo>());

    private LobbyGamesSnapshot ActiveSnapshot() =>
        new(_lobbyId, new ActiveLobbyGame(_gameId, "fake", SyncroGameStatus.Running, 1),
            Array.Empty<LobbyGameInfo>());

    private void SetupOwnershipGranted() =>
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

    private void SetupPlayers(int count, LobbyPlayerRole? role = null)
    {
        var effectiveRole = role ?? LobbyPlayerRole.Playing;
        var players = Enumerable.Range(0, count)
            .Select(i => new LobbyPlayer($"p{i}", null, i == 0, effectiveRole, DateTimeOffset.UtcNow))
            .ToList();
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(players);
    }

    // ─── StartGameAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task StartGame_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateService();
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_ActiveGameExists_ReturnsConflict()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());

        var svc = CreateService();
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Conflict, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_NotOwner_ReturnsNotOwner()
    {
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        // IsHostAsync is called before ownership check — host must be set up
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var svc = CreateService();
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotOwner, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_CallerNotHost_ReturnsUnauthorized()
    {
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);

        var svc = CreateService();
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), "not-host", _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_TooFewPlayers_ReturnsInvalidRequest()
    {
        var runtime = new FakeGameRuntime { MinPlayers = 2 };
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        SetupPlayers(1);

        var svc = CreateService(runtime);
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.InvalidRequest, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_TooManyPlayers_ReturnsInvalidRequest()
    {
        var runtime = new FakeGameRuntime { MaxPlayers = 2 };
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        SetupPlayers(3);

        var svc = CreateService(runtime);
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.InvalidRequest, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_RuntimeThrows_ReturnsGameError()
    {
        var runtime = new FakeGameRuntime { CreateThrows = new InvalidOperationException("boom") };
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        SetupPlayers(1);

        var svc = CreateService(runtime);
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.GameError, result.ReasonCode);
    }

    [Fact]
    public async Task StartGame_Success_SavesStateAndBroadcastsPublicView()
    {
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        SetupPlayers(1);

        var svc = CreateService();
        var result = await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.True(result.Success);
        _stateStore.Verify(s => s.SaveAsync(It.IsAny<GameState>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(_broadcaster.PublicStateUpdated);
    }

    [Fact]
    public async Task StartGame_NullPublicView_NoBroadcast()
    {
        var runtime = new FakeGameRuntime { PublicView = null };
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        SetupPlayers(1);

        var svc = CreateService(runtime);
        await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        Assert.Empty(_broadcaster.PublicStateUpdated);
    }

    [Fact]
    public async Task StartGame_SendsPrivateViewToAllPlayingPlayers()
    {
        var players = new List<LobbyPlayer>
        {
            new(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
            new("player-2", null, false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
            new("spectator", null, false, LobbyPlayerRole.Spectating, DateTimeOffset.UtcNow),
        };
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(players);

        var svc = CreateService();
        await svc.StartGameAsync(new StartGameRequest(_lobbyId, "fake"), HostId, _lobbyId);

        // All Playing players get private state; Spectating players do not
        Assert.Contains(_broadcaster.PrivateStateSent, x => x.PlayerId == HostId);
        Assert.Contains(_broadcaster.PrivateStateSent, x => x.PlayerId == "player-2");
        Assert.DoesNotContain(_broadcaster.PrivateStateSent, x => x.PlayerId == "spectator");
    }

    // ─── SendActionAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task SendAction_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateService();
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), "player", tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_PayloadTooLarge_ReturnsInvalidRequest()
    {
        var options = new SyncroOptions { MaxActionPayloadBytes = 10 };
        var svc = CreateService(options: options);

        var result = await svc.SendActionAsync(
            new SendActionRequest(_lobbyId, _gameId, "ACT", Payload: new string('x', 11)),
            HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.InvalidRequest, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_RateLimited_ReturnsRateLimited()
    {
        var options = new SyncroOptions { ActionRateLimitPerSecond = 2, OwnershipTtl = TimeSpan.FromSeconds(60) };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());

        var svc = CreateService(options: options);
        var req = new SendActionRequest(_lobbyId, _gameId, "ACT");

        // First 2 actions pass
        await svc.SendActionAsync(req, HostId, _lobbyId);
        await svc.SendActionAsync(req, HostId, _lobbyId);

        // 3rd is rate-limited
        var result = await svc.SendActionAsync(req, HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.RateLimited, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_NotOwner_ReturnsNotOwner()
    {
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var svc = CreateService();
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.NotOwner, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_GameNotFound_ReturnsNotFound()
    {
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync((GameState?)null);

        var svc = CreateService();
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.NotFound, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_GameFinished_ReturnsInvalidRequest()
    {
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeState(status: SyncroGameStatus.Finished));

        var svc = CreateService();
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.InvalidRequest, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_SpectatorNotCountedAgainstRateLimit()
    {
        var options = new SyncroOptions { ActionRateLimitPerSecond = 1, OwnershipTtl = TimeSpan.FromSeconds(60) };
        var spectator = new LobbyPlayer(HostId, null, true, LobbyPlayerRole.Spectating, DateTimeOffset.UtcNow);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([spectator]);
        _playerDir.Setup(d => d.GetPlayerAsync(_lobbyId, HostId, It.IsAny<CancellationToken>())).ReturnsAsync(spectator);

        var svc = CreateService(options: options);
        var req = new SendActionRequest(_lobbyId, _gameId, "ACT");

        // Multiple attempts as spectator — all rejected as InvalidRequest, rate limiter not consumed
        for (var i = 0; i < 5; i++)
        {
            var r = await svc.SendActionAsync(req, HostId, _lobbyId);
            Assert.Equal(SyncroReasonCode.InvalidRequest, r.ReasonCode);
        }

        // Switch to Playing — first request must NOT be rate-limited
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());
        var playingPlayer = new LobbyPlayer(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([playingPlayer]);
        _playerDir.Setup(d => d.GetPlayerAsync(_lobbyId, HostId, It.IsAny<CancellationToken>())).ReturnsAsync(playingPlayer);

        var result = await svc.SendActionAsync(req, HostId, _lobbyId);
        Assert.True(result.Accepted);
    }

    [Fact]
    public async Task SendAction_RevisionConflict_ReturnsConflict()
    {
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState(revision: 5));

        var svc = CreateService();
        var result = await svc.SendActionAsync(
            new SendActionRequest(_lobbyId, _gameId, "ACT", ExpectedRevision: 3),
            HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.Conflict, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_RuntimeThrows_ReturnsGameError()
    {
        var runtime = new FakeGameRuntime { ApplyThrows = new Exception("crash") };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());

        var svc = CreateService(runtime);
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.GameError, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_RuntimeRejectsAction_ReturnsRejectReason()
    {
        var runtime = new FakeGameRuntime
        {
            ApplyResultFactory = _ => new ActionResult.Rejected(SyncroReasonCode.InvalidRequest)
        };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());

        var svc = CreateService(runtime);
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.False(result.Accepted);
        Assert.Equal(SyncroReasonCode.InvalidRequest, result.ReasonCode);
    }

    [Fact]
    public async Task SendAction_HappyPath_SavesState_Broadcasts_ReturnsNewRevision()
    {
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState(revision: 1));

        var svc = CreateService();
        var result = await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.True(result.Accepted);
        Assert.Equal(2, result.Revision);
        _stateStore.Verify(s => s.SaveAsync(It.Is<GameState>(g => g.Revision == 2), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(_broadcaster.PublicStateUpdated);
    }

    [Fact]
    public async Task SendAction_HappyPath_UpdatesActiveGameRevision()
    {
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState(revision: 1));

        var svc = CreateService();
        await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        _gameDir.Verify(d => d.SetActiveGameAsync(
            _lobbyId,
            It.Is<ActiveLobbyGame>(a => a.GameId == _gameId && a.Revision == 2),
            It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendAction_NullPrivateView_NoPrivateSend()
    {
        var runtime = new FakeGameRuntime { PrivateView = null };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());

        var svc = CreateService(runtime);
        await svc.SendActionAsync(new SendActionRequest(_lobbyId, _gameId, "ACT"), HostId, _lobbyId);

        Assert.Empty(_broadcaster.PrivateStateSent);
    }

    [Fact]
    public async Task SendAction_RateLimiter_AllowsAfterWindowExpires()
    {
        var options = new SyncroOptions { ActionRateLimitPerSecond = 1, OwnershipTtl = TimeSpan.FromSeconds(60) };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());

        var svc = CreateService(options: options);
        var req = new SendActionRequest(_lobbyId, _gameId, "ACT");

        var first = await svc.SendActionAsync(req, HostId, _lobbyId);
        Assert.True(first.Accepted);

        var blocked = await svc.SendActionAsync(req, HostId, _lobbyId);
        Assert.Equal(SyncroReasonCode.RateLimited, blocked.ReasonCode);

        await Task.Delay(1100); // wait for 1s window to expire

        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState(revision: 2));
        var allowed = await svc.SendActionAsync(req, HostId, _lobbyId);
        Assert.True(allowed.Accepted);
    }

    // ─── AbortGameAsync ───────────────────────────────────────────────────────

    [Fact]
    public async Task AbortGame_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateService();
        var result = await svc.AbortGameAsync(_lobbyId, _gameId, HostId, tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task AbortGame_CallerNotHost_ReturnsUnauthorized()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);

        var svc = CreateService();
        var result = await svc.AbortGameAsync(_lobbyId, _gameId, "not-host", _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task AbortGame_NotOwner_ReturnsNotOwner()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var svc = CreateService();
        var result = await svc.AbortGameAsync(_lobbyId, _gameId, HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotOwner, result.ReasonCode);
    }

    [Fact]
    public async Task AbortGame_GameNotActive_ReturnsNotFound()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());

        var svc = CreateService();
        var result = await svc.AbortGameAsync(_lobbyId, _gameId, HostId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotFound, result.ReasonCode);
    }

    [Fact]
    public async Task AbortGame_HappyPath_UpdatesStatus_BroadcastsAborted()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateService();
        var result = await svc.AbortGameAsync(_lobbyId, _gameId, HostId, _lobbyId);

        Assert.True(result.Success);
        _gameDir.Verify(d => d.UpdateGameStatusAsync(_lobbyId, _gameId, SyncroGameStatus.Aborted, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(_broadcaster.GameAborted);
    }

    [Fact]
    public async Task AbortGame_ResetsSpectatingAndWaitingPlayersToPlaying()
    {
        var players = new List<LobbyPlayer>
        {
            new("p1", null, false, LobbyPlayerRole.Spectating, DateTimeOffset.UtcNow),
            new("p2", null, false, LobbyPlayerRole.Waiting, DateTimeOffset.UtcNow),
            new("p3", null, false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
        };
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        SetupOwnershipGranted();
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(players);

        var svc = CreateService();
        await svc.AbortGameAsync(_lobbyId, _gameId, HostId, _lobbyId);

        _playerDir.Verify(d => d.ResetAllRolesToPlayingAsync(_lobbyId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
