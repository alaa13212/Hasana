namespace Hasana.Domain.Capacity;

/// <summary>What a Weekly capacity counts.</summary>
public enum WeeklyCapacityMeasureKind
{
    /// <summary>The number of dated, assigned, open tasks.</summary>
    TaskCount,

    /// <summary>The sum of one Number custom field name over those tasks.</summary>
    NumberField,

    /// <summary>The sum, in hours, of one Duration custom field name over those tasks.</summary>
    DurationField,
}
