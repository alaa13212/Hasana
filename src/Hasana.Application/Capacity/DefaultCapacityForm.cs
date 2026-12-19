using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Capacity;

/// <summary>What a workspace admin sets as the Organisation default Weekly capacity of one measure.</summary>
public sealed class DefaultCapacityForm
{
    [DefinedValue(Refusal.UnknownCapacityMeasure)]
    public CapacityMeasureKind Kind { get; set; }

    /// <summary>The Number custom field name; empty for task count.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>The default from 0, whole for task count; null removes a field name's default, which task count cannot do.</summary>
    [WeeklyCapacity(Refusal.InvalidWeeklyCapacity)]
    public decimal? Value { get; set; }

    /// <summary>The measure the form sets.</summary>
    public CapacityMeasure Measure => new(Kind, FieldName);
}
