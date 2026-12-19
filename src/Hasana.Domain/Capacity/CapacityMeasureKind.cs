namespace Hasana.Domain.Capacity;

/// <summary>What a Weekly capacity counts.</summary>
public enum CapacityMeasureKind
{
    /// <summary>The number of dated, assigned, open tasks.</summary>
    TaskCount,

    /// <summary>The sum of one Number custom field name over those tasks.</summary>
    NumberField,
}
