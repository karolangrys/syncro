using System.Text.Json.Serialization;
using Syncro.Contracts.Converters;

namespace Syncro.Contracts;

[JsonConverter(typeof(EnumerationJsonConverter<SyncroReasonCode>))]
public sealed class SyncroReasonCode : Enumeration<SyncroReasonCode>
{
    public static readonly SyncroReasonCode Ok             = new(0, "OK");
    public static readonly SyncroReasonCode NotOwner       = new(1, "NOT_OWNER");
    public static readonly SyncroReasonCode Conflict       = new(2, "CONFLICT");
    public static readonly SyncroReasonCode NotFound       = new(3, "NOT_FOUND");
    public static readonly SyncroReasonCode Unauthorized   = new(4, "UNAUTHORIZED");
    public static readonly SyncroReasonCode InvalidRequest = new(5, "INVALID_REQUEST");
    public static readonly SyncroReasonCode RateLimited    = new(6, "RATE_LIMITED");
    public static readonly SyncroReasonCode GameError      = new(7, "GAME_ERROR");
    public static readonly SyncroReasonCode ServiceUnavailable = new(8, "SERVICE_UNAVAILABLE");
    public static readonly SyncroReasonCode Banned         = new(9, "BANNED");

    private SyncroReasonCode(int id, string name) : base(id, name) { }
}
