using Syncro.Contracts;

namespace Syncro.Server.Core.Handlers;

internal interface ISendActionHandler
{
    Task<ActionAck> HandleAsync(SendActionRequest request, string callerId, Guid? tokenLobbyId, CancellationToken ct = default);
}
