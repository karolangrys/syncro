using System.Text.Json.Serialization;
using Syncro.Contracts.Converters;

namespace Syncro.Contracts;

[JsonConverter(typeof(EnumerationJsonConverter<SyncroGameStatus>))]
public sealed class SyncroGameStatus : Enumeration<SyncroGameStatus>
{
    public static readonly SyncroGameStatus Running  = new(0, "RUNNING");
    public static readonly SyncroGameStatus Paused   = new(1, "PAUSED");
    public static readonly SyncroGameStatus Finished = new(2, "FINISHED");
    public static readonly SyncroGameStatus Aborted  = new(3, "ABORTED");

    private SyncroGameStatus(int id, string name) : base(id, name) { }
}
