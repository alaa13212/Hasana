namespace Hasana.Application.Filtering;

/// <summary>How a filter condition compares a field with its values.</summary>
public enum FilterOperator
{
    /// <summary>The words appear in the field.</summary>
    Contains,

    /// <summary>The words do not appear in the field.</summary>
    DoesNotContain,

    /// <summary>The field is one of the values, none counted among them where asked for, or the date falls in the period.</summary>
    Is,

    /// <summary>The field is not one of the values, none counted among them where asked for, or the date falls outside the period.</summary>
    IsNot,

    /// <summary>The number is no smaller.</summary>
    AtLeast,

    /// <summary>The number is no larger.</summary>
    AtMost,

    /// <summary>The date is earlier than the period.</summary>
    Before,

    /// <summary>The date is later than the period.</summary>
    After,

    /// <summary>The date is in the period or earlier.</summary>
    OnOrBefore,

    /// <summary>The date is in the period or later.</summary>
    OnOrAfter,

    /// <summary>The field has no value.</summary>
    IsEmpty,

    /// <summary>The field has a value.</summary>
    IsNotEmpty,
}
