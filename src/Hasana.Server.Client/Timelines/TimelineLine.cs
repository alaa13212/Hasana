using Hasana.Application.Projects;

namespace Hasana.Server.Client.Timelines;

/// <summary>One of a project's dates as a line across its Timeline: its element id, where it stands in pixels from the chart's left edge, the key of its name, and the class that draws it.</summary>
/// <param name="IsNamedBefore">Whether its name stands to its left rather than to its right.</param>
public sealed record TimelineLine(string Id, DateOnly Date, int X, string TextKey, string Class, bool IsNamedBefore)
{
    /// <summary>The start date, the first Target finish once it has moved and the Target finish of <paramref name="dates" />, those set and in reach of <paramref name="scale" />.</summary>
    public static IReadOnlyList<TimelineLine> ListOf(ProjectDates dates, TimelineScale scale)
    {
        List<TimelineLine> lines = new();
        if (dates.Start is { } start)
            lines.Add(new TimelineLine("timeline-start", start, scale.StartOf(start), "StartDate", "is-start", IsNamedBefore: true));

        if (dates is { IsMoved: true, FirstTargetFinish: { } first })
            lines.Add(new TimelineLine("timeline-first-target-finish", first, scale.EndOf(first), "FirstTargetFinish", "is-first", first < dates.TargetFinish));

        if (dates.TargetFinish is { } finish)
            lines.Add(new TimelineLine("timeline-target-finish", finish, scale.EndOf(finish), "TargetFinish", dates.IsLate ? "is-finish is-late" : "is-finish", dates.IsMoved && finish < dates.FirstTargetFinish));

        return lines.Where(line => scale.IsInReach(line.Date)).ToList();
    }
}
