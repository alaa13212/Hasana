using Hasana.Application.Projects;
using Hasana.Application.Sections;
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

    /// <summary>How many rows stand above it.</summary>
    public int CountAbove => Top / HEIGHT;

    /// <summary>The classes that draw the row.</summary>
    public string Class => Kind == TimelineRowKind.Band ? "timeline-row is-section" : Task is { IsUnderParent: true } ? "timeline-row is-subtask" : "timeline-row";

    /// <summary>The style that puts the row in its place.</summary>
    public string Place => $"--top: {Top.ToPixels()}";

    /// <summary>
    ///     The rows of the sections of <paramref name="detail" /> in order: each section's band, then its tasks that have a date, an expanded one followed by its dated subtasks, which stand in
    ///     its place when it has no date itself. What sits in no section has a band only while it has a dated task, and so do its outside tasks, all dated, which come last.
    /// </summary>
    public static IReadOnlyList<TimelineRow> ListOf(ProjectDetail detail)
    {
        TimelineTasks tasks = new(detail);
        List<TimelineRow> rows = new();
        foreach (SectionView section in detail.Sections)
        {
            List<TimelineTask> dated = tasks.In(section).Where(task => task.IsDated).ToList();
            if (section.Id is null && dated.Count == 0)
                continue;

            Add(section, dated);
        }

        if (detail.Dependencies.OutsideTasks.Count > 0)
            Add(null, tasks.Outside);

        return rows;

        void Add(SectionView? section, IEnumerable<TimelineTask> under)
        {
            string key = section is null ? OUTSIDE_KEY : $"section-{SectionKeys.Of(section.Id)}";
            rows.Add(new TimelineRow(TimelineRowKind.Band, key, section, null, rows.Count * HEIGHT));
            foreach (TimelineTask task in under)
                rows.Add(new TimelineRow(TimelineRowKind.Task, $"task-{task.Row.Id}", section, task, rows.Count * HEIGHT));
        }
    }
}
