using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>Where a task lives in one project: the section it sits in and its place among that section's tasks.</summary>
[PrimaryKey(nameof(TaskId), nameof(ProjectId))]
[Index(nameof(ProjectId), nameof(SectionId), nameof(Position))]
public sealed class TaskHome : ITaskScoped
{
    public long TaskId { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the section the task sits in; null for a task in no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>Where the task stands among the tasks of its section in this project, counting from 1.</summary>
    public int Position { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Project Project { get; set; } = null!;

    public Section? Section { get; set; }

    /// <summary>Gives <paramref name="homes" /> the places 1, 2, 3 and on, in the order given.</summary>
    public static void Number(IEnumerable<TaskHome> homes)
    {
        int position = 0;
        foreach (TaskHome home in homes)
            home.Position = ++position;
    }
}
