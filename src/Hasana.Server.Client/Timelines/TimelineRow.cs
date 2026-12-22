using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>One line of a Timeline: a section's band, or a dated task under it, with how far down it stands in pixels.</summary>
/// <param name="Key">What tells the row from every other row.</param>
/// <param name="Task">The task on the row; null for a section's band.</param>
public sealed record TimelineRow(TimelineRowKind Kind, string Key, SectionView Section, TimelineTask? Task, int Top)
{
    /// <summary>The height of every row, in pixels.</summary>
    public const int HEIGHT = 36;

    /// <summary>The classes that draw the row.</summary>
    public string Class => Kind == TimelineRowKind.Section ? "timeline-row is-section" : "timeline-row";

    /// <summary>The style that puts the row in its place.</summary>
    public string Place => $"--top: {Top.ToPixels()}";

    /// <summary>The rows of the sections of <paramref name="detail" /> in order: each section's band, then its tasks that have a date. What sits in no section has a band only while it has a dated task.</summary>
    public static IReadOnlyList<TimelineRow> ListOf(ProjectDetail detail)
    {
        Dictionary<long, TaskDateRights> rights = detail.DateRights.ToDictionary(right => right.TaskId);
        List<TimelineRow> rows = new();
        foreach (SectionView section in detail.Sections)
        {
            List<TaskRow> dated = section.Tasks.Where(task => task.DueDate is not null).ToList();
            if (section.Id is null && dated.Count == 0)
                continue;

            rows.Add(new TimelineRow(TimelineRowKind.Section, $"section-{SectionKeys.Of(section.Id)}", section, null, rows.Count * HEIGHT));
            foreach (TaskRow task in dated)
                rows.Add(new TimelineRow(TimelineRowKind.Task, $"task-{task.Id}", section, new TimelineTask(task, rights.GetValueOrDefault(task.Id)), rows.Count * HEIGHT));
        }

        return rows;
    }
}
