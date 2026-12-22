namespace Hasana.Server.Client.Timelines;

/// <summary>Where names of a project's dates stand over its Timeline: at one line, or side by side at the outermost of lines close together.</summary>
/// <param name="X">The line they stand at, in pixels from the chart's left edge.</param>
/// <param name="IsBefore">Whether they stand to the line's left.</param>
public sealed record TimelineNamePlace(int X, bool IsBefore, IReadOnlyList<TimelineLine> Lines)
{
    /// <summary>The room the longest name takes, in pixels.</summary>
    private const int NAME_WIDTH = 120;

    /// <summary>The places of the names of <paramref name="lines" /> on <paramref name="scale" />; the name of a date being dragged stands alone.</summary>
    public static IReadOnlyList<TimelineNamePlace> ListOf(IReadOnlyList<TimelineLine> lines, TimelineScale scale)
    {
        List<TimelineNamePlace> places = new();
        foreach (TimelineLine line in lines.OrderBy(line => line.XOn(scale)))
        {
            int x = line.XOn(scale);
            bool isBefore = line.IsNamedBeforeOn(scale);
            int beside = places.FindIndex(place => place.IsBefore == isBefore && x - place.X < NAME_WIDTH && !line.IsMoving && !place.Lines[0].IsMoving);
            if (beside < 0)
                places.Add(new TimelineNamePlace(x, isBefore, [line]));
            else
                places[beside] = new TimelineNamePlace(isBefore ? x : places[beside].X, isBefore, [.. places[beside].Lines, line]);
        }

        return places;
    }
}
