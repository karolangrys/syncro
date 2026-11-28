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
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Handlers.Pipeline;
using Syncro.Server.Core.Services;
using Syncro.Server.Core.Timers;

namespace Syncro.Tests.Core;

public class GameActionApplierTests
{
    private readonly Mock<IGameStateStore> _stateStoreMock;
    private readonly Mock<IGameEventStore> _eventStoreMock;
    private readonly Mock<ILobbyGameDirectory> _gameDirMock;
    private readonly Mock<ILobbyDirectory> _lobbyDirMock;

    private readonly Mock<IGameRuntimeRegistry> _runtimeRegMock;
    private readonly Mock<IGameTimerExecutor> _timerExecMock;
    private readonly Mock<IGameCompletionOrchestrator> _orchestratorMock;
    private readonly Mock<ITtlRefreshTracker> _ttlMock;
    private readonly Mock<IOptionsMonitor<SyncroOptions>> _optionsMock;

    private readonly GameActionApplier _applier;
    private readonly Mock<IGameLifecycle> _runtimeMock;

    public GameActionApplierTests()
    {
        _stateStoreMock = new Mock<IGameStateStore>();
        _stateStoreMock.Setup(s => s.SaveAsync(It.IsAny<GameState>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _eventStoreMock = new Mock<IGameEventStore>();
        _gameDirMock = new Mock<ILobbyGameDirectory>();
        _lobbyDirMock = new Mock<ILobbyDirectory>();

        _runtimeMock = new Mock<IGameLifecycle>();
        _runtimeMock.Setup(r => r.GameType).Returns("TestGame");

        _runtimeRegMock = new Mock<IGameRuntimeRegistry>();
        var runtime = _runtimeMock.Object;
        _runtimeRegMock.Setup(r => r.TryGetRuntime("TestGame", out runtime)).Returns(true);

        _timerExecMock = new Mock<IGameTimerExecutor>();
        _orchestratorMock = new Mock<IGameCompletionOrchestrator>();
        _ttlMock = new Mock<ITtlRefreshTracker>();

        _optionsMock = new Mock<IOptionsMonitor<SyncroOptions>>();
        _optionsMock.Setup(o => o.CurrentValue).Returns(new SyncroOptions { GameRuntimeTimeout = TimeSpan.FromSeconds(5) });

        var postApplySteps = new IPostApplyStep[]
        {
            new EventAppendStep(_eventStoreMock.Object, _optionsMock.Object),
            new ActiveGameSyncStep(_gameDirMock.Object, _optionsMock.Object),
            new TtlRefreshStep(_ttlMock.Object, _lobbyDirMock.Object, _optionsMock.Object),
            new TimerRescheduleStep(_timerExecMock.Object),
            new CompletionDetectStep(_orchestratorMock.Object, NullLogger<CompletionDetectStep>.Instance),
        };

        _applier = new GameActionApplier(
            _runtimeRegMock.Object,
            _stateStoreMock.Object,
            postApplySteps,
            _optionsMock.Object,
            NullLogger<GameActionApplier>.Instance
        );
    }

    [Fact]
    public async Task ApplyCoreAsync_WhenRuntimeReturnsInvalidRevision_ShouldRejectAndNotCrash()
    {
        var gameId = Guid.NewGuid();
        var currentState = new GameState(gameId, Guid.NewGuid(), "TestGame", SyncroGameStatus.Running, 10, default);
        
        // Runtime returns same revision (10) which is invalid
        var newState = currentState with { Revision = 10 };
        _runtimeMock.Setup(r => r.ApplyActionAsync(currentState, "Act", null, "p1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult.Accepted(newState));

        var res = await _applier.ApplyCoreAsync(currentState, "Act", null, "p1", currentState.LobbyId, CancellationToken.None);

        Assert.False(res.Ack.Accepted);
        Assert.Equal(SyncroReasonCode.GameError, res.Ack.ReasonCode);
    }

    [Fact]
    public async Task ApplyCoreAsync_WhenCasConflict_ShouldReturnConflict()
    {
        var gameId = Guid.NewGuid();
        var currentState = new GameState(gameId, Guid.NewGuid(), "TestGame", SyncroGameStatus.Running, 10, default);
        var newState = currentState with { Revision = 11 };

        _runtimeMock.Setup(r => r.ApplyActionAsync(currentState, "Act", null, "p1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult.Accepted(newState));
        _stateStoreMock.Setup(s => s.SaveAsync(newState, It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var res = await _applier.ApplyCoreAsync(currentState, "Act", null, "p1", currentState.LobbyId, CancellationToken.None);

        Assert.False(res.Ack.Accepted);
        Assert.Equal(SyncroReasonCode.Conflict, res.Ack.ReasonCode);
        _eventStoreMock.Verify(e => e.AppendEventsAsync(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<IReadOnlyList<GameEvent>>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApplyCoreAsync_WhenValidAction_ShouldAppendEventsAndSaveState()
    {
        var gameId = Guid.NewGuid();
        var currentState = new GameState(gameId, Guid.NewGuid(), "TestGame", SyncroGameStatus.Running, 10, default);
        var newState = currentState with { Revision = 11 };
        var events = new[] { new GameEvent("EvType", default) };

        _runtimeMock.Setup(r => r.ApplyActionAsync(currentState, "Act", null, "p1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult.Accepted(newState, events));

        var res = await _applier.ApplyCoreAsync(currentState, "Act", null, "p1", currentState.LobbyId, CancellationToken.None);

        Assert.True(res.Ack.Accepted);
        Assert.Equal(11, res.Ack.Revision);
        Assert.NotNull(res.Events);
        Assert.Single(res.Events);

        _stateStoreMock.Verify(s => s.SaveAsync(newState, It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
        _eventStoreMock.Verify(e => e.AppendEventsAsync(gameId, 11, events, It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
