namespace Syncro.Contracts;

public sealed record LobbyPlayer(
    string PlayerId,
    string? UserName,
    bool IsHost,
    LobbyPlayerRole Role,
    DateTimeOffset JoinedAt,
    bool IsReady = false);
