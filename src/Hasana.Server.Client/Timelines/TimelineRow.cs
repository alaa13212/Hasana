using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>One line of a Timeline, with how far down it stands in pixels: a band, which names a section or the group of tasks outside the project, or a dated task under it.</summary>
/// <param name="Section">The section the row belongs to; null in the group of tasks outside the project.</param>
/// <param name="Task">The task on the row; null for a band.</param>
public sealed record TimelineRow(TimelineRowKind Kind, string Key, SectionView? Section, TimelineTask? Task, int Top)
{
    /// <summary>The height of every row, in pixels.</summary>
    public const int HEIGHT = 36;

    /// <summary>What tells the band of the tasks outside the project from every other row.</summary>
    private const string OUTSIDE_KEY = "section-outside";

    /// <summary>Whether the row's task is in other projects only.</summary>
    public bool IsOutside => Task is { IsOutside: true };

    /// <summary>The classes that draw the row.</summary>
    public string Class => Kind == TimelineRowKind.Band ? "timeline-row is-section" : "timeline-row";

    /// <summary>The style that puts the row in its place.</summary>
    public string Place => $"--top: {Top.ToPixels()}";

    /// <summary>
    ///     The rows of the sections of <paramref name="detail" /> in order: each section's band, then its tasks that have a date. What sits in no section has a band only while
    ///     it has a dated task, and so do its outside tasks, all dated, which come last.
    /// </summary>
    public static IReadOnlyList<TimelineRow> ListOf(ProjectDetail detail)
    {
        Dictionary<long, TaskDateRights> rights = detail.DateRights.ToDictionary(right => right.TaskId);
        List<TimelineRow> rows = new();
        foreach (SectionView section in detail.Sections)
        {
            List<TaskRow> dated = section.Tasks.Where(task => task.DueDate is not null).ToList();
            if (section.Id is null && dated.Count == 0)
                continue;

            Add(section, dated);
        }

        if (detail.Dependencies.OutsideTasks.Count > 0)
            Add(null, detail.Dependencies.OutsideTasks);

        return rows;

        void Add(SectionView? section, IReadOnlyList<TaskRow> tasks)
        {
            string key = section is null ? OUTSIDE_KEY : $"section-{SectionKeys.Of(section.Id)}";
            rows.Add(new TimelineRow(TimelineRowKind.Band, key, section, null, rows.Count * HEIGHT));
            foreach (TaskRow task in tasks)
                rows.Add(new TimelineRow(TimelineRowKind.Task, $"task-{task.Id}", section, new TimelineTask(task, rights.GetValueOrDefault(task.Id)) { IsOutside = section is null }, rows.Count * HEIGHT));
        }
    }
}
