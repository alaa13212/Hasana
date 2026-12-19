using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Capacity;

/// <summary>What a workspace admin or lead sets as one member's Weekly capacity of one measure.</summary>
public sealed class MemberCapacityForm
{
    public long PersonId { get; set; }

    [DefinedValue(Refusal.UnknownCapacityMeasure)]
    public CapacityMeasureKind Kind { get; set; }

    /// <summary>The Number custom field name; empty for task count.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>The member's capacity from 0, whole for task count; null returns them to the default.</summary>
    [WeeklyCapacity(Refusal.InvalidWeeklyCapacity)]
    public decimal? Value { get; set; }

    /// <summary>The measure the form sets.</summary>
    public CapacityMeasure Measure => new(Kind, FieldName);
}
