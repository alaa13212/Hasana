using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Capacity;

/// <summary>A Weekly capacity of one measure, as the Organisation default or as one member's override.</summary>
public abstract class WeeklyCapacityBase
{
    public long Id { get; set; }

    public WeeklyCapacityMeasureKind Kind { get; set; }

    [StringLength(WeeklyCapacityMeasure.MAX_FIELD_NAME_LENGTH)] public string FieldName { get; set; } = string.Empty;

    /// <summary>The most a member should carry in a week, from 0.</summary>
    public decimal Value { get; set; }

    /// <summary>The measure the capacity is of.</summary>
    public WeeklyCapacityMeasure Measure => new(Kind, FieldName);
}
