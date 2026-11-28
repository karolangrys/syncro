namespace Syncro.Server.Abstractions.Services;

public interface ILobbyLeaveService
{
    Task LeaveAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
    Task HandleDisconnectAsync(Guid lobbyId, string playerId, CancellationToken ct = default);
}
