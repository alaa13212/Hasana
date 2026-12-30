namespace Hasana.Domain.Tasks;

/// <summary>What kind of value a custom field or Portfolio field holds; a Portfolio field is never a Date or a Duration.</summary>
public enum CustomFieldKind
{
    /// <summary>Free text.</summary>
    Text,

    /// <summary>A number, whole or with decimals.</summary>
    Number,

    /// <summary>One of the field's named options.</summary>
    Dropdown,

    /// <summary>A day without a time.</summary>
    Date,

    /// <summary>A length of time in whole minutes, kept in seconds.</summary>
    Duration,
}
