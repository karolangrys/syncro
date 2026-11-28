using System.Text.Json;

namespace Syncro.Contracts;

public sealed record CommandResult(
    bool Success,
    SyncroReasonCode ReasonCode,
    string? Message = null,
    int? RetryAfterMs = null,
    JsonElement? Payload = null) : ISyncroResult;
