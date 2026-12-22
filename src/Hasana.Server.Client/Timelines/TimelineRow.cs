using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>One line of a Timeline: a band, of a section or with none of the tasks outside the project, or a dated task under it, with how far down it stands in pixels.</summary>
/// <param name="Key">What tells the row from every other row.</param>
/// <param name="Task">The task on the row; null for a section's band.</param>
public sealed record TimelineRow(TimelineRowKind Kind, string Key, SectionView? Section, TimelineTask? Task, int Top)
{
    /// <summary>The height of every row, in pixels.</summary>
    public const int HEIGHT = 36;

    /// <summary>What tells the band of the tasks outside the project from every other row.</summary>
    private const string OUTSIDE_KEY = "section-outside";

    /// <summary>Whether the row's task is in other projects only.</summary>
    public bool IsOutside => Task is not null && Section is null;

    /// <summary>The classes that draw the row.</summary>
    public string Class => Kind == TimelineRowKind.Section ? "timeline-row is-section" : "timeline-row";

    /// <summary>The style that puts the row in its place.</summary>
    public string Place => $"--top: {Top.ToPixels()}";

    /// <summary>
    ///     The rows of <paramref name="sections" /> in order: each section's band, then its tasks that have a date. What sits in no section has a band only while
    ///     it has a dated task, and so do <paramref name="outsideTasks" />, all dated, which come last.
    /// </summary>
    public static IReadOnlyList<TimelineRow> ListOf(IEnumerable<SectionView> sections, IReadOnlyList<TaskRow> outsideTasks)
    {
        List<TimelineRow> rows = new();
        foreach (SectionView section in sections)
        {
            List<TaskRow> dated = section.Tasks.Where(task => task.DueDate is not null).ToList();
            if (section.Id is null && dated.Count == 0)
                continue;

            Add(section, dated);
        }

        if (outsideTasks.Count > 0)
            Add(null, outsideTasks);

        return rows;

        void Add(SectionView? section, IReadOnlyList<TaskRow> tasks)
        {
            string key = section is null ? OUTSIDE_KEY : $"section-{SectionKeys.Of(section.Id)}";
            rows.Add(new TimelineRow(TimelineRowKind.Section, key, section, null, rows.Count * HEIGHT));
            foreach (TaskRow task in tasks)
                rows.Add(new TimelineRow(TimelineRowKind.Task, $"task-{task.Id}", section, new TimelineTask(task), rows.Count * HEIGHT));
        }
    }
}
