using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Core.InMemory;
using Syncro.Server.Core.Locking;
using Syncro.Server.Core.Services;
using Syncro.Tests.Helpers;

namespace Syncro.Tests;

public sealed class LobbyManagementAndSecurityTests
{
    private readonly InMemoryLobbyStore _lobbyStore = new();
    private readonly InMemoryLobbyPlayerDirectory _playerDir = new();
    private readonly InMemoryLobbyGameDirectory _gameDir = new();
    private readonly InMemoryLobbyBanStore _banStore = new();
    private readonly InMemoryOwnershipStore _ownershipStore = new();
    private readonly FakeBroadcaster _broadcaster = new();
    private readonly Guid _lobbyId = Guid.NewGuid();

    private (LobbyPlayerManagementService Mgmt, LobbyLeaveService Leave, LobbyJoinService Join) CreateServices()
    {
        var opts = TestOptions.Monitor(new SyncroOptions());
        var lockProvider = new LobbyLockProvider();
        var rateLimiter = new InMemoryActionRateLimiter(opts);
        var executor = new DistributedGameExecutor(
            _ownershipStore,
            lockProvider,
            opts,
            NullLogger<DistributedGameExecutor>.Instance);

        var runtime = new FakeGameRuntime { SpectatingAllowed = true };
        var registryMock = new Mock<IGameRuntimeRegistry>();
        IGameLifecycle? outRt = runtime;
        registryMock.Setup(r => r.TryGetRuntime("fake", out outRt)).Returns(true);

        var mgmt = new LobbyPlayerManagementService(
            _playerDir,
            _banStore,
            _lobbyStore,
            rateLimiter,
            _broadcaster,
            executor,
            opts,
            NullLogger<LobbyPlayerManagementService>.Instance);

        var leave = new LobbyLeaveService(
            _lobbyStore,
            _playerDir,
            _broadcaster,
            rateLimiter,
            lockProvider,
            _ownershipStore,
            opts,
            NullLogger<LobbyLeaveService>.Instance);

        var join = new LobbyJoinService(
            _lobbyStore,
            _playerDir,
            _gameDir,
            _lobbyStore,
            _banStore,
            new LobbyRoleAssigner(registryMock.Object),
            new LateJoinerStateSync(_broadcaster),
            _broadcaster,
            executor,
            opts,
            NullLogger<LobbyJoinService>.Instance);

        return (mgmt, leave, join);
    }

    [Fact]
    public async Task ToggleReady_TokenLobbyMismatch_ReturnsUnauthorized()
    {
        var (mgmt, _, _) = CreateServices();
        var res = await mgmt.ToggleReadyAsync(_lobbyId, "p1", true, tokenLobbyId: Guid.NewGuid());

        Assert.False(res.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, res.ReasonCode);
    }

    [Fact]
    public async Task KickPlayer_TokenLobbyMismatch_ReturnsUnauthorized()
    {
        var (mgmt, _, _) = CreateServices();
        var res = await mgmt.KickPlayerAsync(_lobbyId, "p2", "host", tokenLobbyId: Guid.NewGuid());

        Assert.False(res.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, res.ReasonCode);
    }

    [Fact]
    public async Task KickPlayer_ByHost_BansPlayer_BroadcastsKick_AndBlocksRejoin()
    {
        var (mgmt, _, join) = CreateServices();
        await _lobbyStore.CreateLobbyAsync(_lobbyId, "host", "shard-1", "http://localhost:5001", "ABCD2345", TimeSpan.FromHours(1));
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "host", "Host", _lobbyId);
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "troublemaker", "Troll", _lobbyId);

        var kickRes = await mgmt.KickPlayerAsync(_lobbyId, "troublemaker", "host", _lobbyId);
        Assert.True(kickRes.Success);
        Assert.True(await _banStore.IsPlayerBannedAsync(_lobbyId, "troublemaker"));
        Assert.Contains(_broadcaster.PlayerKickedSent, k => k.PlayerId == "troublemaker");

        var rejoinRes = await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "troublemaker", "Troll", _lobbyId);
        Assert.False(rejoinRes.Success);
        Assert.Equal(SyncroReasonCode.Banned, rejoinRes.ReasonCode);
    }

    [Fact]
    public async Task ExplicitHostLeave_TransfersHostToRemainingPlayer()
    {
        var (_, leave, join) = CreateServices();
        await _lobbyStore.CreateLobbyAsync(_lobbyId, "host", "shard-1", "http://localhost:5001", "ABCD2345", TimeSpan.FromHours(1));
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "host", "Alice", _lobbyId);
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "p2", "Bob", _lobbyId);

        await leave.LeaveAsync(_lobbyId, "host");

        var newHost = await _lobbyStore.GetHostAsync(_lobbyId);
        Assert.Equal("p2", newHost);

        var players = await _playerDir.GetPlayersAsync(_lobbyId);
        var bob = Assert.Single(players);
        Assert.Equal("p2", bob.PlayerId);
        Assert.True(bob.IsHost);
    }

    [Fact]
    public async Task ReconnectDuringActiveGame_ParticipantPreservesPlayingRole_StrangerBecomesSpectator()
    {
        var (_, leave, join) = CreateServices();
        await _lobbyStore.CreateLobbyAsync(_lobbyId, "host", "shard-1", "http://localhost:5001", "ABCD2345", TimeSpan.FromHours(1));
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "host", "Alice", _lobbyId);
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "p2", "Bob", _lobbyId);

        var gameId = Guid.NewGuid();
        await _gameDir.AddAndSetActiveGameAsync(
            _lobbyId,
            new LobbyGameInfo(gameId, "fake", SyncroGameStatus.Running, DateTimeOffset.UtcNow),
            new ActiveLobbyGame(gameId, "fake", SyncroGameStatus.Running, 1, ["host", "p2"]),
            TimeSpan.FromHours(1));

        // Bob briefly disconnects mid-game and reconnects
        await leave.HandleDisconnectAsync(_lobbyId, "p2");
        var rejoinRes = await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "p2", null, _lobbyId);
        Assert.True(rejoinRes.Success);

        var bob = await _playerDir.GetPlayerAsync(_lobbyId, "p2");
        Assert.NotNull(bob);
        Assert.Equal(LobbyPlayerRole.Playing, bob.Role);

        // Stranger joins mid-game -> gets Spectating role
        await join.JoinLobbyAsync(new JoinLobbyRequest(_lobbyId), "stranger", "Eve", _lobbyId);
        var eve = await _playerDir.GetPlayerAsync(_lobbyId, "stranger");
        Assert.NotNull(eve);
        Assert.Equal(LobbyPlayerRole.Spectating, eve.Role);
    }
}
