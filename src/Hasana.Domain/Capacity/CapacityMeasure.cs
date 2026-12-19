namespace Hasana.Domain.Capacity;

/// <summary>One thing a Weekly capacity measures: task count, or the sum of one Number custom field name.</summary>
/// <param name="Kind">What is counted.</param>
/// <param name="FieldName">The Number custom field name for <see cref="CapacityMeasureKind.NumberField" />; empty for task count.</param>
public readonly record struct CapacityMeasure(CapacityMeasureKind Kind, string FieldName)
{
    /// <summary>The longest field name a measure holds, as a custom field's.</summary>
    public const int MAX_FIELD_NAME_LENGTH = 200;

    /// <summary>The task count measure.</summary>
    public static readonly CapacityMeasure TASK_COUNT = new(CapacityMeasureKind.TaskCount, string.Empty);

    /// <summary>The measure of the Number custom field name <paramref name="name" />.</summary>
    public static CapacityMeasure OfField(string name) => new(CapacityMeasureKind.NumberField, name);

    /// <summary>Whether <paramref name="other" /> measures the same thing, field names compared ignoring case.</summary>
    public bool IsSameAs(CapacityMeasure other) =>
        Kind == other.Kind && string.Equals(FieldName, other.FieldName, StringComparison.OrdinalIgnoreCase);
}
