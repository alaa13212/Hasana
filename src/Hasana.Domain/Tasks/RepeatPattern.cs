namespace Hasana.Domain.Tasks;

/// <summary>What a person chooses for a <see cref="Repeat" />: how often, in which unit and on which weekdays.</summary>
public readonly record struct RepeatPattern(RepeatKind Kind, RepeatUnit Unit, int Interval, IReadOnlyList<DayOfWeek> Weekdays)
{
    /// <summary>The most any interval counts.</summary>
    public const int MAX_INTERVAL = 365;

    /// <summary>Whether the pattern needs weekdays to date a copy.</summary>
    public bool ShouldHaveWeekdays => Kind == RepeatKind.Weekly || Kind is RepeatKind.Custom && Unit == RepeatUnit.Week;
}
