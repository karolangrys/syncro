using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Runtime.Abstractions;
using Syncro.Server.Abstractions.Authorization;
using Syncro.Server.Core;
using Syncro.Server.Core.Services;
using Syncro.Tests.Helpers;

namespace Syncro.Tests;

public class GameQueryServiceTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly Mock<ILobbyGameDirectory> _gameDir = new();
    private readonly Mock<IGameStateStore> _stateStore = new();
    private readonly Mock<IGameAuthorizationService> _authService = new();

    private readonly Guid _lobbyId = Guid.NewGuid();
    private readonly Guid _gameId = Guid.NewGuid();
    private const string PlayerId = "player-1";

    private GameQueryService CreateService(FakeGameRuntime? runtime = null)
    {
        var rt = runtime ?? new FakeGameRuntime();
        var registry = new GameRuntimeRegistry([rt]);
        _authService.Setup(a => a.IsInLobbyAsync(_lobbyId, PlayerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _authService.Setup(a => a.GetPlayingPlayerAsync(_lobbyId, PlayerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LobbyPlayer(PlayerId, null, false, LobbyPlayerRole.Playing, DateTimeOffset.UtcNow));
        return new GameQueryService(_gameDir.Object, _stateStore.Object, Mock.Of<IGameEventStore>(), registry, _authService.Object,
            NullLogger<GameQueryService>.Instance);
    }

    private GameState MakeState(long revision = 1, SyncroGameStatus? status = null) =>
        new(_gameId, _lobbyId, "fake", status ?? SyncroGameStatus.Running, revision,
            JsonDocument.Parse("{\"raw\":42}").RootElement.Clone());

    private LobbyGamesSnapshot EmptySnapshot() =>
        new(_lobbyId, null, Array.Empty<LobbyGameInfo>());

    private LobbyGamesSnapshot ActiveSnapshot() =>
        new(_lobbyId, new ActiveLobbyGame(_gameId, "fake", SyncroGameStatus.Running, 1),
            Array.Empty<LobbyGameInfo>());

    [Fact]
    public async Task GetLobbyGamesSnapshot_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateService();
        var result = await svc.GetLobbyGamesSnapshotAsync(_lobbyId, PlayerId, tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task GetLobbyGamesSnapshot_HappyPath_ReturnsCamelCaseSnapshot()
    {
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(EmptySnapshot());

        var svc = CreateService();
        var result = await svc.GetLobbyGamesSnapshotAsync(_lobbyId, PlayerId, _lobbyId);

        Assert.True(result.Success);
        Assert.True(result.Payload.HasValue);
        Assert.True(result.Payload.Value.TryGetProperty("lobbyId", out _));
        var snapshot = result.Payload.Value.Deserialize<LobbyGamesSnapshot>(WebJson);
        Assert.NotNull(snapshot);
    }

    [Fact]
    public async Task RequestFullState_TokenMismatch_ReturnsUnauthorized()
    {
        var svc = CreateService();
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, tokenLobbyId: Guid.NewGuid());

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.Unauthorized, result.ReasonCode);
    }

    [Fact]
    public async Task RequestFullState_GameNotFound_ReturnsNotFound()
    {
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync((GameState?)null);

        var svc = CreateService();
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotFound, result.ReasonCode);
    }

    [Fact]
    public async Task RequestFullState_GameNotInLobby_ReturnsNotFound()
    {
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new LobbyGamesSnapshot(_lobbyId,
                new ActiveLobbyGame(Guid.NewGuid(), "fake", SyncroGameStatus.Running, 1),
                Array.Empty<LobbyGameInfo>()));

        var svc = CreateService();
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, _lobbyId);

        Assert.False(result.Success);
        Assert.Equal(SyncroReasonCode.NotFound, result.ReasonCode);
    }

    [Fact]
    public async Task RequestFullState_FinishedLobbyGame_RemainsQueryable()
    {
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeState(revision: 5, status: SyncroGameStatus.Finished));
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new LobbyGamesSnapshot(
                _lobbyId,
                ActiveGame: null,
                Games: [new LobbyGameInfo(_gameId, "fake", SyncroGameStatus.Finished, DateTimeOffset.UtcNow)]));

        var svc = CreateService();
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, _lobbyId);

        Assert.True(result.Success);
        var payload = result.Payload!.Value.Deserialize<FullStateResponse>(WebJson);
        Assert.NotNull(payload);
        Assert.Equal(5, payload.Revision);
    }

    [Fact]
    public async Task RequestFullState_HappyPath_ReturnsPublicAndPrivateViews()
    {
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());

        var svc = CreateService();
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, _lobbyId);

        Assert.True(result.Success);
        Assert.True(result.Payload.HasValue);
        Assert.True(result.Payload.Value.TryGetProperty("gameId", out _));
        var payload = result.Payload.Value.Deserialize<FullStateResponse>(WebJson);
        Assert.NotNull(payload);
        Assert.NotNull(payload.PublicState);
        Assert.NotNull(payload.PrivateState);
    }

    [Fact]
    public async Task RequestFullState_NullPublicView_ReturnsNullPublicState()
    {
        var runtime = new FakeGameRuntime { PublicView = null };
        _stateStore.Setup(s => s.LoadAsync(_gameId, It.IsAny<CancellationToken>())).ReturnsAsync(MakeState());
        _gameDir.Setup(d => d.GetSnapshotAsync(_lobbyId, It.IsAny<CancellationToken>())).ReturnsAsync(ActiveSnapshot());

        var svc = CreateService(runtime);
        var result = await svc.RequestFullStateAsync(new RequestFullStateRequest(_lobbyId, _gameId), PlayerId, _lobbyId);

        Assert.True(result.Success);
        Assert.True(result.Payload.HasValue);
        var payload = result.Payload.Value.Deserialize<FullStateResponse>(WebJson);
        Assert.NotNull(payload);
        Assert.Null(payload.PublicState);
    }
}
