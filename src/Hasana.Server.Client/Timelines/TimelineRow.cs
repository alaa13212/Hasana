using Hasana.Application.Sections;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Timelines;

/// <summary>One line of a Timeline: a section's band, or a dated task under it, with how far down it stands in pixels.</summary>
/// <param name="Task">The task on the row; null for the section's band.</param>
public sealed record TimelineRow(SectionView Section, TaskRow? Task, int Top)
{
    /// <summary>The height of every row, in pixels.</summary>
    public const int HEIGHT = 36;

    /// <summary>The rows of <paramref name="sections" /> in order: each section's band, then its tasks that have a date. What sits in no section has a band only while it has a dated task.</summary>
    public static IReadOnlyList<TimelineRow> ListOf(IEnumerable<SectionView> sections)
    {
        List<TimelineRow> rows = new();
        foreach (SectionView section in sections)
        {
            List<TaskRow> dated = section.Tasks.Where(task => task.DueDate is not null).ToList();
            if (section.Id is null && dated.Count == 0)
                continue;

            rows.Add(new TimelineRow(section, null, rows.Count * HEIGHT));
            foreach (TaskRow task in dated)
                rows.Add(new TimelineRow(section, task, rows.Count * HEIGHT));
        }

        return rows;
    }
}
