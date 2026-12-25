using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>Custom fields of any project that are of one kind and have a name in common, however it is cased.</summary>
public readonly record struct NamedField
{
    /// <summary>The name, lower-cased.</summary>
    public string Name { get; }

    public CustomFieldKind Kind { get; }

    public NamedField(string name, CustomFieldKind kind) => (Name, Kind) = (name.ToLowerInvariant(), kind);
}
