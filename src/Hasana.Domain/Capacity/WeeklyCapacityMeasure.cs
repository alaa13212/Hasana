namespace Hasana.Domain.Capacity;

/// <summary>One thing a Weekly capacity measures: task count, or the sum of one Number or, in hours, one Duration custom field name.</summary>
/// <param name="Kind">What is counted.</param>
/// <param name="FieldName">The custom field name; empty for task count.</param>
public readonly record struct WeeklyCapacityMeasure(WeeklyCapacityMeasureKind Kind, string FieldName)
{
    /// <summary>The longest field name a measure holds.</summary>
    public const int MAX_FIELD_NAME_LENGTH = 200;

    /// <summary>The most tasks a week a member carries until the workspace says otherwise.</summary>
    public const int DEFAULT_TASK_COUNT = 6;

    /// <summary>The largest Weekly capacity of any measure.</summary>
    public const decimal MAX_VALUE = 1_000_000_000m;

    /// <summary>The task count measure.</summary>
    public static readonly WeeklyCapacityMeasure TASK_COUNT = new(WeeklyCapacityMeasureKind.TaskCount, string.Empty);

    /// <summary>Whether the measure counts tasks.</summary>
    public bool IsTaskCount => Kind == WeeklyCapacityMeasureKind.TaskCount;

    /// <summary>Whether the measure sums a Duration field, in hours.</summary>
    public bool IsDuration => Kind == WeeklyCapacityMeasureKind.DurationField;

    /// <summary>The Weekly capacity every member has for the measure until the workspace sets one: 6 tasks, and none for a field name.</summary>
    public decimal? BuiltInDefault => IsTaskCount ? DEFAULT_TASK_COUNT : null;

    /// <summary>The measure of the Number custom field name <paramref name="name" />.</summary>
    public static WeeklyCapacityMeasure OfNumber(string name) => new(WeeklyCapacityMeasureKind.NumberField, name);

    /// <summary>The measure of the Duration custom field name <paramref name="name" />.</summary>
    public static WeeklyCapacityMeasure OfDuration(string name) => new(WeeklyCapacityMeasureKind.DurationField, name);

    /// <summary>Whether <paramref name="other" /> measures the same thing, field names compared ignoring case.</summary>
    public bool IsSameAs(WeeklyCapacityMeasure other) =>
        Kind == other.Kind && (IsTaskCount || string.Equals(FieldName, other.FieldName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="value" /> suits this measure: whole for task count, any for a field name.</summary>
    public bool Accepts(decimal value) => !IsTaskCount || value == decimal.Truncate(value);

    /// <summary>Whether <paramref name="value" /> may be set as the Organisation default; none is only for a field name, as task count always has one.</summary>
    public bool AcceptsAsDefault(decimal? value) => value is { } given ? Accepts(given) : !IsTaskCount;
}
