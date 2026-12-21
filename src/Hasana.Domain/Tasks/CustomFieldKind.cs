namespace Hasana.Domain.Tasks;

/// <summary>What kind of value a custom field or Portfolio field holds.</summary>
public enum CustomFieldKind
{
    /// <summary>Free text.</summary>
    Text,

    /// <summary>A number, whole or with decimals.</summary>
    Number,

    /// <summary>One of the field's named options.</summary>
    Dropdown,
}
