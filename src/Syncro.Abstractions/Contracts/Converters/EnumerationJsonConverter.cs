using System.Text.Json;
using System.Text.Json.Serialization;

namespace Syncro.Contracts.Converters;

/// <summary>
/// JSON converter for <see cref="Enumeration{T}"/> subclasses.
/// Writes as string (Name). Reads both string (Name) and integer (Id) for backward compatibility.
/// </summary>
public sealed class EnumerationJsonConverter<T> : JsonConverter<T>
    where T : Enumeration<T>
{
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            var id = reader.GetInt32();
            return Enumeration<T>.FromId(id)
                ?? throw new JsonException($"Unknown {typeof(T).Name} id: {id}");
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            var name = reader.GetString()!;
            return Enumeration<T>.FromName(name)
                ?? throw new JsonException($"Unknown {typeof(T).Name} value: '{name}'");
        }
        throw new JsonException($"Cannot deserialize {reader.TokenType} as {typeof(T).Name}");
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Name);
}
