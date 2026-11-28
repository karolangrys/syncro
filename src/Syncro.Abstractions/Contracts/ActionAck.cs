namespace Syncro.Contracts;

public sealed record ActionAck(
    bool Accepted,
    SyncroReasonCode ReasonCode,
    long Revision,
    int? RetryAfterMs = null,
    string? ErrorCode = null,
    string? Message = null) : ISyncroResult;
