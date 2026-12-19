using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Capacity;

/// <summary>What is set as a Weekly capacity of one measure.</summary>
public abstract class WeeklyCapacityFormBase
{
    [DefinedValue(Refusal.UnknownWeeklyCapacityMeasure)]
    public WeeklyCapacityMeasureKind Kind { get; set; }

    /// <summary>The Number custom field name; empty for task count.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>The capacity from 0, whole for task count; null removes it, which task count's default cannot do.</summary>
    [WeeklyCapacity(Refusal.InvalidWeeklyCapacity)]
    public decimal? Value { get; set; }

    /// <summary>The measure the form sets.</summary>
    public WeeklyCapacityMeasure Measure => new(Kind, FieldName);
}
