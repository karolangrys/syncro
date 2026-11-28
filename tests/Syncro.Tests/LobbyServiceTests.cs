using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Syncro.Contracts;
using Syncro.Persistence;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime;
using Syncro.Runtime.Abstractions;
using Syncro.Server;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.InMemory;
using Syncro.Server.Core.Locking;
using Syncro.Server.Core.Services;
using Syncro.Tests.Helpers;

namespace Syncro.Tests;

public class LobbyServiceTests
{
    private readonly Mock<ILobbyDirectory> _lobbyDir = new();
    private readonly Mock<ILobbyHostStore> _hostStore = new();
    private readonly Mock<ILobbyPlayerDirectory> _playerDir = new();
    private readonly Mock<ILobbyGameDirectory> _gameDir = new();
    private readonly Mock<ILobbyBanStore> _banStore = new();
    private readonly Mock<IOwnershipStore> _ownership = new();
    private readonly Mock<IGameRuntimeRegistry> _runtimeRegistry = new();
    private readonly FakeBroadcaster _broadcaster = new();

    private readonly Guid _lobbyId = Guid.NewGuid();
    private const string HostId = "host-player";
    private const string PlayerId = "player-1";

    public LobbyServiceTests()
    {
        // Ownership is granted by default — tests checking NotOwner set their own setup.
        _ownership.Setup(o => o.TryAcquireAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private LobbyJoinService CreateJoinService(SyncroOptions? options = null)
    {
        var opts = TestOptions.Monitor(options ?? new SyncroOptions());
        var executor = new DistributedGameExecutor(
            _ownership.Object,
            new LobbyLockProvider(),
            opts,
            NullLogger<DistributedGameExecutor>.Instance);

        var roleAssigner = new LobbyRoleAssigner(_runtimeRegistry.Object);
        var lateJoinerSync = new LateJoinerStateSync(_broadcaster);

        return new LobbyJoinService(
            _lobbyDir.Object,
            _playerDir.Object,
            _gameDir.Object,
            _hostStore.Object,
            _banStore.Object,
            roleAssigner,
            lateJoinerSync,
            _broadcaster,
            executor,
            opts,
            NullLogger<LobbyJoinService>.Instance);
    }

    private LobbyLeaveService CreateLeaveService(SyncroOptions? options = null)
    {
        var opts = TestOptions.Monitor(options ?? new SyncroOptions());
        var rateLimiter = new InMemoryActionRateLimiter(opts);
        return new LobbyLeaveService(
            _hostStore.Object,
            _playerDir.Object,
            _broadcaster,
            rateLimiter,
            new LobbyLockProvider(),
            _ownership.Object,
            opts,
            NullLogger<LobbyLeaveService>.Instance);
    }

    private HostTransferService CreateTransferService(SyncroOptions? options = null)
    {
        var opts = TestOptions.Monitor(options ?? new SyncroOptions());
        return new HostTransferService(
            _hostStore.Object,
            _playerDir.Object,
            _broadcaster,
            new LobbyLockProvider(),
            opts,
            NullLogger<HostTransferService>.Instance);
    }

    private LobbyGamesSnapshot EmptySnapshot() =>
        new(_lobbyId, null, Array.Empty<LobbyGameInfo>());

    private LobbyGamesSnapshot ActiveGameSnapshot(bool spectating) =>
        new(_lobbyId,
            new ActiveLobbyGame(Guid.NewGuid(), "fake", SyncroGameStatus.Running, 1),
            Array.Empty<LobbyGameInfo>());

    // ─── JoinLobbyAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task JoinLobby_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateJoinService();
        var result = await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task JoinLobby_NoActiveGame_AssignsPlayingRole()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        LobbyPlayer? captured = null;
        _playerDir.Setup(d => d.AddPlayerAsync(_lobbyId, It.IsAny<LobbyPlayer>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, LobbyPlayer, TimeSpan, CancellationToken>((_, p, _, _) => captured = p)
            .Returns(Task.CompletedTask);

        var svc = CreateJoinService();
        var result = await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, _lobbyId);

        Assert.True(result.Success);
        Assert.NotNull(captured);
        Assert.Equal(LobbyPlayerRole.Playing, captured!.Role);
        Assert.Single(_broadcaster.LobbyPlayersUpdated);
    }

    [Fact]
    public async Task JoinLobby_ActiveGame_SpectatingAllowed_AssignsSpectatingRole()
    {
        var runtime = new FakeGameRuntime { SpectatingAllowed = true };
        IGameLifecycle? runtimeOut = runtime;
        _runtimeRegistry.Setup(r => r.TryGetRuntime("fake", out runtimeOut)).Returns(true);
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveGameSnapshot(spectating: true));
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        LobbyPlayer? captured = null;
        _playerDir.Setup(d => d.AddPlayerAsync(_lobbyId, It.IsAny<LobbyPlayer>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, LobbyPlayer, TimeSpan, CancellationToken>((_, p, _, _) => captured = p)
            .Returns(Task.CompletedTask);

        var svc = CreateJoinService();
        await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, _lobbyId);

        Assert.Equal(LobbyPlayerRole.Spectating, captured!.Role);
        Assert.Contains(_broadcaster.PublicStatePendingSent, x => x.PlayerId == PlayerId);
    }

    [Fact]
    public async Task JoinLobby_ActiveGame_SpectatingNotAllowed_AssignsWaitingRole()
    {
        var runtime = new FakeGameRuntime { SpectatingAllowed = false };
        IGameLifecycle? runtimeOut = runtime;
        _runtimeRegistry.Setup(r => r.TryGetRuntime("fake", out runtimeOut)).Returns(true);
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveGameSnapshot(spectating: false));
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        LobbyPlayer? captured = null;
        _playerDir.Setup(d => d.AddPlayerAsync(_lobbyId, It.IsAny<LobbyPlayer>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, LobbyPlayer, TimeSpan, CancellationToken>((_, p, _, _) => captured = p)
            .Returns(Task.CompletedTask);

        var svc = CreateJoinService();
        await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, _lobbyId);

        Assert.Equal(LobbyPlayerRole.Waiting, captured!.Role);
        Assert.Contains(_broadcaster.GameInProgressSent, x => x.PlayerId == PlayerId);
    }

    [Fact]
    public async Task JoinLobby_SetsIsHostTrue_WhenPlayerIsLobbyHost()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(PlayerId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        LobbyPlayer? captured = null;
        _playerDir.Setup(d => d.AddPlayerAsync(_lobbyId, It.IsAny<LobbyPlayer>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, LobbyPlayer, TimeSpan, CancellationToken>((_, p, _, _) => captured = p)
            .Returns(Task.CompletedTask);

        var svc = CreateJoinService();
        await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, _lobbyId);

        Assert.True(captured!.IsHost);
    }

    [Fact]
    public async Task JoinLobby_PushesLobbyGamesUpdated_ToJoiningPlayerOnly()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateJoinService();
        await svc.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), PlayerId, null, _lobbyId);

        Assert.Contains(_broadcaster.LobbyGamesUpdatedSent, x => x.PlayerId == PlayerId);
        Assert.Empty(_broadcaster.LobbyGames); // NOT broadcast to group
    }

    // ─── LeaveAsync ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Leave_RemovesPlayer_AndBroadcastsPlayerLeft_WhenLobbyBecomesEmpty()
    {
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateLeaveService();
        await svc.LeaveAsync(_lobbyId, PlayerId);

        _playerDir.Verify(d => d.RemovePlayerAsync(_lobbyId, PlayerId, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(_broadcaster.PlayerLeft);
        Assert.Empty(_broadcaster.LobbyPlayersUpdated); // no broadcast when lobby is empty
    }

    [Fact]
    public async Task Leave_BroadcastsUpdatedPlayerList()
    {
        var remaining = new List<LobbyPlayer>
        {
            new(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow)
        };
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(remaining);

        var svc = CreateLeaveService();
        await svc.LeaveAsync(_lobbyId, PlayerId);

        Assert.Single(_broadcaster.LobbyPlayersUpdated);
        Assert.Equal(remaining, _broadcaster.LobbyPlayersUpdated[0].Players);
    }

    // ─── HandleDisconnectAsync ───────────────────────────────────────────────

    [Fact]
    public async Task HandleDisconnect_NonHost_NoHostTransfer()
    {
        var remaining = new List<LobbyPlayer>
        {
            new(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow)
        };
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(remaining);

        var svc = CreateLeaveService();
        await svc.HandleDisconnectAsync(_lobbyId, PlayerId);

        _hostStore.Verify(d => d.SetHostAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Single(_broadcaster.PlayerLeft);
        Assert.Single(_broadcaster.LobbyPlayersUpdated);
    }

    [Fact]
    public async Task HandleDisconnect_LobbyEmpty_CleansUpAndSkipsBroadcast()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateLeaveService();
        await svc.HandleDisconnectAsync(_lobbyId, PlayerId);

        Assert.Single(_broadcaster.PlayerLeft);
        Assert.Empty(_broadcaster.LobbyPlayersUpdated); // no broadcast — lobby is empty
    }

    [Fact]
    public async Task HandleDisconnect_Host_TransfersToNextPlayer()
    {
        var next = new LobbyPlayer("next-player", null, false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow);
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([next]);

        var svc = CreateLeaveService();
        await svc.HandleDisconnectAsync(_lobbyId, HostId);

        _hostStore.Verify(d => d.SetHostAsync(_lobbyId, "next-player", It.IsAny<CancellationToken>()), Times.Once);
        _playerDir.Verify(d => d.UpdatePlayerHostAsync(_lobbyId, "next-player", true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleDisconnect_Host_NoRemainingPlayers_NoTransfer()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateLeaveService();
        await svc.HandleDisconnectAsync(_lobbyId, HostId);

        _hostStore.Verify(d => d.SetHostAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ─── TransferOwnershipAsync ───────────────────────────────────────────────

    [Fact]
    public async Task TransferOwnership_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateTransferService();
        var result = await svc.TransferOwnershipAsync(_lobbyId, HostId, "target", tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task TransferOwnership_CallerNotHost_ReturnsUnauthorized()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);

        var svc = CreateTransferService();
        var result = await svc.TransferOwnershipAsync(_lobbyId, callerId: "other-player", "target", _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task TransferOwnership_TargetNotInLobby_ReturnsNotFound()
    {
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var svc = CreateTransferService();
        var result = await svc.TransferOwnershipAsync(_lobbyId, HostId, "missing-player", _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotFound, result.ReasonCode);
    }

    [Fact]
    public async Task TransferOwnership_HappyPath_UpdatesBothPlayers_AndBroadcasts()
    {
        const string target = "target-player";
        var players = new List<LobbyPlayer>
        {
            new(HostId, null, true, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
            new(target, null, false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow),
        };
        _hostStore.Setup(d => d.GetHostAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(HostId);
        _playerDir.Setup(d => d.GetPlayersAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(players);

        var svc = CreateTransferService();
        var result = await svc.TransferOwnershipAsync(_lobbyId, HostId, target, _lobbyId);

        Assert.True(result.Success);
        _hostStore.Verify(d => d.SetHostAsync(_lobbyId, target, It.IsAny<CancellationToken>()), Times.Once);
        _playerDir.Verify(d => d.UpdatePlayerHostAsync(_lobbyId, HostId, false, It.IsAny<CancellationToken>()), Times.Once);
        _playerDir.Verify(d => d.UpdatePlayerHostAsync(_lobbyId, target, true, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(_broadcaster.LobbyPlayersUpdated);
    }
}
