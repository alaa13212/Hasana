using Hasana.Domain.Capacity;

namespace Hasana.Application.Capacity;

/// <summary>One measure of a member's Weekly capacity: the default, null when there is none, and their override, null when they follow it.</summary>
public sealed record WeeklyCapacityLine(WeeklyCapacityMeasure Measure, decimal? Default, decimal? Override)
{
    /// <summary>The capacity that applies: the override, else the default; null when the member has none for this measure.</summary>
    public decimal? Effective => Override ?? Default;
}
