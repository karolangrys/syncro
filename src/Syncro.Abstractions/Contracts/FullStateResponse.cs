using System.Text.Json;

namespace Syncro.Contracts;

public sealed record FullStateResponse(Guid GameId, long Revision, JsonElement? PublicState, JsonElement? PrivateState);
