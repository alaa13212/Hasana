using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>A dependency between two bars of a Timeline, with the line that draws it.</summary>
public sealed record TimelineLink(DependencyLine Dependency, TaskRow Blocking, TaskRow Blocked, TimelineRoute Route)
{
    /// <summary>The element id of the line.</summary>
    public string Id => $"timeline-link-{Blocking.Id.ToInvariantString()}-{Blocked.Id.ToInvariantString()}";

    /// <summary>The links of <paramref name="lines" /> whose two tasks both stand on <paramref name="chart" />, those in conflict last, on top.</summary>
    public static IReadOnlyList<TimelineLink> ListOf(IEnumerable<DependencyLine> lines, (IReadOnlyList<TimelineRow> Rows, TimelineScale Scale) chart)
    {
        Dictionary<long, TimelineRow> byTask = chart.Rows.Where(row => row.Task is not null).ToDictionary(row => row.Task!.Row.Id);
        List<TimelineLink> links = new();
        foreach (DependencyLine line in lines.OrderBy(line => line.IsInConflict))
        {
            if (byTask.TryGetValue(line.BlockingTaskId, out TimelineRow? blocking) && byTask.TryGetValue(line.BlockedTaskId, out TimelineRow? blocked))
                links.Add(new TimelineLink(line, blocking.Task!.Row, blocked.Task!.Row, TimelineRoute.Between((BoxOf(blocking), BoxOf(blocked)), line.Type)));
        }

        return links;

        TimelineBox BoxOf(TimelineRow row) => new(row.Task!.EndsOn(chart.Scale), row.Top);
    }

    /// <summary>Whether one of the link's tasks is the one with <paramref name="taskId" />.</summary>
    public bool Touches(long? taskId) => Blocking.Id == taskId || Blocked.Id == taskId;
}
