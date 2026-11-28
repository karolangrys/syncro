using System.Text.Json;

namespace Syncro.Contracts;

public sealed record PublicStateUpdated(Guid LobbyId, Guid GameId, string GameType, long Revision, JsonElement State);
