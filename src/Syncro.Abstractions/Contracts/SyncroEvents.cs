namespace Syncro.Contracts;

public static class SyncroEvents
{
    public const string PrivateStateUpdated = nameof(PrivateStateUpdated);
    public const string PublicStateUpdated  = nameof(PublicStateUpdated);
    public const string PublicStatePending  = nameof(PublicStatePending);
    public const string GameInProgress      = nameof(GameInProgress);
    public const string LobbyGamesUpdated   = nameof(LobbyGamesUpdated);
    public const string LobbyPlayersUpdated = nameof(LobbyPlayersUpdated);
    public const string PlayerLeft          = nameof(PlayerLeft);
    public const string PlayerKicked        = nameof(PlayerKicked);
    public const string GameAborted         = nameof(GameAborted);
    public const string GameFinished        = nameof(GameFinished);
    public const string GameEventsEmitted   = nameof(GameEventsEmitted);
}
