using System.Text.Json;
using Syncro.Contracts;

namespace Syncro.Runtime.Abstractions;

public record GameState(
    Guid GameId,
    Guid LobbyId,
    string GameType,
    SyncroGameStatus Status,
    long Revision,
    JsonElement Data);
