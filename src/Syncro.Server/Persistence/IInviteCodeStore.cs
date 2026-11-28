namespace Syncro.Persistence.Abstractions;

public interface IInviteCodeStore
{
    Task<string?> GetInviteCodeAsync(Guid lobbyId, CancellationToken ct = default);
    Task<Guid?> GetLobbyByInviteCodeAsync(string inviteCode, CancellationToken ct = default);
}
