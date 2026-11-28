using System.Text.Json;

namespace Syncro.Contracts;

/// <summary>
/// Represents a domain event produced by a game runtime.
/// </summary>
public sealed record GameEvent(string EventType, JsonElement? Payload);
