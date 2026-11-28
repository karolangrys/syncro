using System.Text.Json.Serialization;
using Syncro.Contracts.Converters;

namespace Syncro.Contracts;

[JsonConverter(typeof(EnumerationJsonConverter<LobbyPlayerRole>))]
public sealed class LobbyPlayerRole : Enumeration<LobbyPlayerRole>
{
    // Id values match the original enum backing integers for backward compatibility.
    public static readonly LobbyPlayerRole Playing    = new(0, "PLAYING");
    public static readonly LobbyPlayerRole Spectating = new(1, "SPECTATING");
    public static readonly LobbyPlayerRole Waiting    = new(2, "WAITING");

    private LobbyPlayerRole(int id, string name) : base(id, name) { }
}
