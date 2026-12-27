using Hasana.Domain.Capacity;

namespace Hasana.Application.Capacity;

/// <summary>One measure of a member's Weekly capacity: the default, null when there is none, and their override, null when they follow it.</summary>
public sealed record WeeklyCapacityLine(WeeklyCapacityMeasure Measure, decimal? Default, decimal? Override)
{
    /// <summary>The capacity that applies: the override, else the default; null when the member has none for this measure.</summary>
    public decimal? Effective => Override ?? Default;

    /// <summary>The line with another Organisation default, null for none.</summary>
    public WeeklyCapacityLine WithDefault(decimal? value) => this with { Default = value };

    /// <summary>The line with another capacity of the member's own, null for the default.</summary>
    public WeeklyCapacityLine WithOverride(decimal? value) => this with { Override = value };
}
