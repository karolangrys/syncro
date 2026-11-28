using System.Text.Json;

namespace Syncro.Contracts;

public sealed record PrivateStateUpdated(Guid LobbyId, Guid GameId, string GameType, long Revision, JsonElement State);
