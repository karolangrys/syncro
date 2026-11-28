namespace Syncro.Server.Core.Services;

internal interface ITtlRefreshTracker
{
    bool ShouldRefreshAndMark(Guid lobbyId, TimeSpan interval);
    void Clear(Guid lobbyId);
}
