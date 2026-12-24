using Hasana.Application.Projects;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Timelines;

/// <summary>One of a project's dates as its Timeline draws it, a line, or its Calendar view, a flag on its day: its element id, the key of its name, and the class that colours it.</summary>
/// <param name="IsAtDayEnd">Whether the Timeline's line stands at the end of its day rather than at the start.</param>
/// <param name="IsNamedBefore">Whether its name stands to its left rather than to its right while the chart reaches its date.</param>
public sealed record TimelineLine(string Id, DateOnly Date, string TextKey, string Class, bool IsAtDayEnd, bool IsNamedBefore)
{
    /// <summary>The date a drag of the line's name moves; null for the first Target finish, which never moves.</summary>
    public TimelineFlag? Flag { get; private init; }

    /// <summary>Whether the date is being dragged.</summary>
    public bool IsMoving { get; private init; }

    /// <summary>The start date, the first Target finish once it has moved and the Target finish of <paramref name="dates" />, those set; <paramref name="moving" /> is the one being dragged, null for none.</summary>
    public static IReadOnlyList<TimelineLine> ListOf(ProjectDates dates, TimelineFlag? moving = null)
    {
        List<TimelineLine> lines = new();
        if (dates.Start is { } start)
            lines.Add(new TimelineLine("timeline-start", start, "StartDate", "is-start", IsAtDayEnd: false, IsNamedBefore: true) { Flag = TimelineFlag.Start, IsMoving = moving == TimelineFlag.Start });

        if (dates is { IsMoved: true, FirstTargetFinish: { } first })
            lines.Add(new TimelineLine("timeline-first-target-finish", first, "FirstTargetFinish", "is-first", IsAtDayEnd: true, first < dates.TargetFinish));

        if (dates.TargetFinish is { } finish)
            lines.Add(new TimelineLine("timeline-target-finish", finish, "TargetFinish", dates.IsLate ? "is-finish is-late" : "is-finish", IsAtDayEnd: true, dates.IsMoved && finish < dates.FirstTargetFinish) { Flag = TimelineFlag.TargetFinish, IsMoving = moving == TimelineFlag.TargetFinish });

        return lines;
    }

    /// <summary>Where the line stands on <paramref name="scale" />, in pixels from the chart's left edge; every date out of reach on one side stands at one place.</summary>
    public int XOn(TimelineScale scale) => IsAtDayEnd && scale.IsInReach(Date) ? scale.EndOf(Date) : scale.StartOf(Date);

    /// <summary>Whether the name stands to the line's left on <paramref name="scale" />; the name of a date out of reach stands on the side of today.</summary>
    public bool IsNamedBeforeOn(TimelineScale scale) => scale.IsInReach(Date) ? IsNamedBefore : XOn(scale) > scale.Today;
}
