namespace Syncro.Contracts;

public interface ISyncroResult
{
    SyncroReasonCode ReasonCode { get; }
    int? RetryAfterMs { get; }
}
