using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Syncro.Contracts;

/// <summary>
/// DDD Enumeration base class — a type-safe alternative to plain enum/string constants.
/// Supports serialization as string (with backward-compatible int deserialization via <see cref="Converters.EnumerationJsonConverter{T}"/>).
/// </summary>
public abstract class Enumeration<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T> : IEquatable<Enumeration<T>>
    where T : Enumeration<T>
{
    public int    Id   { get; }
    public string Name { get; }

    protected Enumeration(int id, string name)
    {
        Id   = id;
        Name = name;
    }

    private static readonly Lazy<(IReadOnlyList<T> All, Dictionary<string, T> ByName, Dictionary<int, T> ById)> Registry = new(() =>
    {
        RuntimeHelpers.RunClassConstructor(typeof(T).TypeHandle);
        var all = typeof(T)
            .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(f => f.FieldType == typeof(T))
            .Select(f => (T)f.GetValue(null)!)
            .ToList()
            .AsReadOnly();

        var byName = all.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        var byId = all.ToDictionary(e => e.Id);
        return (all, byName, byId);
    });

    /// <summary>Returns the instance whose <see cref="Name"/> matches (case-insensitive), or null.</summary>
    public static T? FromName(string name) =>
        Registry.Value.ByName.TryGetValue(name, out var value) ? value : null;

    /// <summary>Returns the instance whose <see cref="Id"/> matches, or null.</summary>
    public static T? FromId(int id) =>
        Registry.Value.ById.TryGetValue(id, out var value) ? value : null;

    /// <summary>Returns all instances declared as public static fields on <typeparamref name="T"/>.</summary>
    public static IReadOnlyList<T> GetAll() => Registry.Value.All;

    public static explicit operator string(Enumeration<T> e) => e.Name;
    public static explicit operator int(Enumeration<T> e)   => e.Id;

    public override string ToString() => Name;

    public bool Equals(Enumeration<T>? other) => other is not null && Id == other.Id;
    public override bool Equals(object? obj)  => obj is Enumeration<T> other && Equals(other);
    public override int  GetHashCode()        => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Enumeration<T>? left, Enumeration<T>? right) =>
        ReferenceEquals(left, right) || (left is not null && left.Equals(right));

    public static bool operator !=(Enumeration<T>? left, Enumeration<T>? right) => !(left == right);
}
