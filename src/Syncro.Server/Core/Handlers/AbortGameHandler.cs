using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Syncro.Contracts;
using Syncro.Persistence.Abstractions;
using Syncro.Server.Abstractions;
using Syncro.Server.Abstractions.Locking;
using Syncro.Server.Core.Services;

namespace Syncro.Server.Core.Handlers;

internal sealed class AbortGameHandler : IAbortGameHandler
{
    private readonly ILobbyGameDirectory _gameDirectory;
    private readonly IGameCompletionOrchestrator _completionOrchestrator;
    private readonly IDistributedGameExecutor _executor;
    private readonly IOptionsMonitor<SyncroOptions> _optionsMonitor;
    private readonly ILogger<AbortGameHandler> _logger;

    public AbortGameHandler(
        ILobbyGameDirectory gameDirectory,
        IGameCompletionOrchestrator completionOrchestrator,
        IDistributedGameExecutor executor,
        IOptionsMonitor<SyncroOptions> options,
        ILogger<AbortGameHandler> logger)
    {
        _gameDirectory = gameDirectory;
        _completionOrchestrator = completionOrchestrator;
        _executor = executor;
        _optionsMonitor = options;
        _logger = logger;
    }

    public Task<CommandResult> HandleAsync(Guid lobbyId, Guid gameId, string callerId, Guid? tokenLobbyId, CancellationToken ct = default) =>
        _executor.ExecuteAsync(
            lobbyId,
            operation: innerCt => ExecuteAbortAsync(lobbyId, gameId, callerId, innerCt),
            onNotOwner: _ =>
            {
                _logger.LogWarning("AbortGame: ownership denied for lobby {LobbyId} by {CallerId}", lobbyId, callerId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.NotOwner, RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            onLockTimeout: _ =>
            {
                _logger.LogWarning("AbortGame: lock timeout for lobby {LobbyId}", lobbyId);
                return Task.FromResult(new CommandResult(false, SyncroReasonCode.ServiceUnavailable, "Lobby is busy", RetryAfterMs: _optionsMonitor.CurrentValue.DefaultRetryAfterMs));
            },
            ct: ct);

    private async Task<CommandResult> ExecuteAbortAsync(Guid lobbyId, Guid gameId, string callerId, CancellationToken ct)
    {
        var snapshot = await _gameDirectory.GetSnapshotAsync(lobbyId, ct).ConfigureAwait(false);
        if (snapshot.ActiveGame?.GameId != gameId)
            return new CommandResult(false, SyncroReasonCode.NotFound, "Game not found or not active");
        if (!snapshot.ActiveGame.IsActive)
            return new CommandResult(false, SyncroReasonCode.InvalidRequest, "Game is already finished");

        _logger.LogInformation("Game {GameId} in lobby {LobbyId} aborted by {PlayerId}", gameId, lobbyId, callerId);
        await _completionOrchestrator.CompleteAsync(lobbyId, gameId, SyncroGameStatus.Aborted, callerId, ct).ConfigureAwait(false);

        return new CommandResult(true, SyncroReasonCode.Ok, "Game aborted");
    }
}
