using System.Text.Json.Serialization;

namespace Syncro.Contracts;

public sealed record ActiveLobbyGame(
    Guid GameId,
    string GameType,
    SyncroGameStatus Status,
    long Revision,
    IReadOnlyList<string>? PlayerIds = null)
{
    [JsonIgnore]
    public bool IsActive => Status == SyncroGameStatus.Running || Status == SyncroGameStatus.Paused;
}
