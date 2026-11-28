using Syncro.Contracts;

namespace Syncro.Server.Abstractions.Authorization;

public static class TokenLobbyValidator
{
    public static bool IsValid(Guid? tokenLobbyId, Guid lobbyId) => tokenLobbyId == lobbyId;

    public static CommandResult UnauthorizedResult() =>
        new(false, SyncroReasonCode.Unauthorized, "Token lobby mismatch");

    public static ActionAck UnauthorizedAck() =>
        new(false, SyncroReasonCode.Unauthorized, Revision: -1);
}
