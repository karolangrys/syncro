using Microsoft.Extensions.DependencyInjection;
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
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Core.Handlers;
using Syncro.Server.Core.Locking;
using Syncro.Server.Core.Services;
using Syncro.Server.Core.Timers;
using Syncro.Tests.Helpers;

namespace Syncro.Tests;

public class GameTimerExecutorTests
{
    private readonly Mock<IOwnershipStore> _ownership = new();
    private readonly Mock<ILobbyLockProvider> _lockProvider = new();
    private readonly Mock<IGameStateStore> _stateStore = new();
    private readonly Mock<IGameActionCore> _actionCore = new();
    private readonly Mock<IGameTimerService> _timerService = new();

    private readonly Guid _lobbyId = Guid.NewGuid();
    private readonly Guid _gameId = Guid.NewGuid();

    // Captures the callback registered with IGameTimerService.Schedule
    private Func<CancellationToken, Task>? _capturedCallback;

    public GameTimerExecutorTests()
    {
        // Capture Schedule callback so tests can trigger it manually
        _timerService
            .Setup(t => t.Schedule(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<Func<CancellationToken, Task>>()))
            .Callback<Guid, string, TimeSpan, Func<CancellationToken, Task>>((_, _, _, cb) => _capturedCallback = cb);

        // Default: lobby lock is always acquirable
        var semaphore = new SemaphoreSlim(1, 1);
        _lockProvider.Setup(l => l.GetLock(It.IsAny<Guid>())).Returns(semaphore);

        // Default: ApplyTimerCoreAsync succeeds
        _actionCore
            .Setup(a => a.ApplyTimerCoreAsync(It.IsAny<GameState>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApplyCoreResult(new ActionAck(true, SyncroReasonCode.Ok, 2)));
    }

    private GameTimerExecutor CreateExecutor(FakeGameRuntime? runtime = null)
    {
        var rt = runtime ?? new FakeGameRuntime();
        var opts = TestOptions.Monitor(new SyncroOptions { OwnershipTtl = TimeSpan.FromSeconds(60), GameRuntimeTimeout = TimeSpan.FromMilliseconds(5000) });

        var distributedExecutor = new DistributedGameExecutor(
            _ownership.Object,
            _lockProvider.Object,
            opts,
            NullLogger<DistributedGameExecutor>.Instance);

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider.Setup(sp => sp.GetService(typeof(IDistributedGameExecutor))).Returns(distributedExecutor);
        serviceProvider.Setup(sp => sp.GetService(typeof(IGameStateStore))).Returns(_stateStore.Object);
        serviceProvider.Setup(sp => sp.GetService(typeof(IGameActionCore))).Returns(_actionCore.Object);
        serviceProvider.Setup(sp => sp.GetService(typeof(IPostActionPublisher))).Returns(Mock.Of<IPostActionPublisher>());

        var scope = new Mock<IServiceScope>();
        scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);

        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(scope.Object);

        return new GameTimerExecutor(
            scopeFactory.Object,
            _timerService.Object,
            NullLogger<GameTimerExecutor>.Instance);
    }

    private GameState MakeState(long revision = 1, SyncroGameStatus? status = null) =>
        new(_gameId, _lobbyId, "fake", status ?? SyncroGameStatus.Running, revision,
            System.Text.Json.JsonDocument.Parse("{}").RootElement);

    private void SetupOwnershipGranted() =>
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

    // ─── ScheduleIfNeeded ─────────────────────────────────────────────────────

    [Fact]
    public void ScheduleIfNeeded_NonTimedRuntime_DoesNotSchedule()
    {
        var nonTimedRuntime = new Mock<IGameLifecycle>();
        nonTimedRuntime.Setup(r => r.GameType).Returns("non-timed");

        var executor = CreateExecutor();
        executor.ScheduleIfNeeded(nonTimedRuntime.Object, MakeState(), _lobbyId);

        _timerService.Verify(t => t.Schedule(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<Func<CancellationToken, Task>>()), Times.Never);
    }

    [Fact]
    public void ScheduleIfNeeded_NullDelay_DoesNotScheduleOrCancel()
    {
        var runtime = new FakeGameRuntime { TimerDelay = null };
        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        _timerService.Verify(t => t.Cancel(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        _timerService.Verify(t => t.Schedule(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<Func<CancellationToken, Task>>()), Times.Never);
    }

    [Fact]
    public void ScheduleIfNeeded_WithDelay_SchedulesTimer()
    {
        var runtime = new FakeGameRuntime { TimerDelay = TimeSpan.FromSeconds(5) };
        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        _timerService.Verify(t => t.Schedule(_gameId, "fake_timer", TimeSpan.FromSeconds(5), It.IsAny<Func<CancellationToken, Task>>()), Times.Once);
    }

    [Fact]
    public void CancelAll_DelegatesToTimerService()
    {
        var executor = CreateExecutor();
        executor.CancelAll(_gameId);

        _timerService.Verify(t => t.CancelAll(_gameId), Times.Once);
    }

    // ─── HandleTimerExpiredAsync (via captured callback) ──────────────────────

    [Fact]
    public async Task HandleTimerExpired_NotOwner_SkipsExecution()
    {
        var runtime = new FakeGameRuntime { TimerDelay = TimeSpan.FromSeconds(1) };
        _ownership.Setup(o => o.TryAcquireAsync(_lobbyId, It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        await _capturedCallback!(CancellationToken.None);

        _stateStore.Verify(s => s.LoadAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _actionCore.Verify(a => a.ApplyCoreAsync(It.IsAny<GameState>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleTimerExpired_StateNotFound_DoesNotCallActionCore()
    {
        var runtime = new FakeGameRuntime { TimerDelay = TimeSpan.FromSeconds(1) };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync((GameState?)null);

        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        await _capturedCallback!(CancellationToken.None);

        _actionCore.Verify(a => a.ApplyCoreAsync(It.IsAny<GameState>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleTimerExpired_StateNotRunning_DoesNotCallActionCore()
    {
        var runtime = new FakeGameRuntime { TimerDelay = TimeSpan.FromSeconds(1) };
        SetupOwnershipGranted();
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeState(status: SyncroGameStatus.Finished));

        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        await _capturedCallback!(CancellationToken.None);

        _actionCore.Verify(a => a.ApplyCoreAsync(It.IsAny<GameState>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleTimerExpired_HappyPath_CallsActionCoreWithSystemPlayer()
    {
        var runtime = new FakeGameRuntime { TimerDelay = TimeSpan.FromSeconds(1) };
        SetupOwnershipGranted();
        var state = MakeState(revision: 1);
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(state);

        var executor = CreateExecutor(runtime);
        executor.ScheduleIfNeeded(runtime, MakeState(), _lobbyId);

        await _capturedCallback!(CancellationToken.None);

        _actionCore.Verify(a => a.ApplyTimerCoreAsync(
            state,
            "fake_timer",
            _lobbyId,
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
