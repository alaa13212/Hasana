using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>Where a task lives in one project: the section it sits in and its place among that section's tasks.</summary>
[PrimaryKey(nameof(TaskId), nameof(ProjectId))]
[Index(nameof(ProjectId), nameof(SectionId), nameof(Position))]
public sealed class TaskHome : ITaskScoped, ISectioned
{
    private long? _sectionId;

    public long TaskId { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the section the task sits in; null for a task in no section.</summary>
    public long? SectionId
    {
        get => _sectionId;
        set
        {
            if (value == _sectionId)
                return;

            _sectionId = value;
            RemovedSectionId = null;
        }
    }

    /// <summary>The id of the removed section the task sat in and goes back to with it; null once the task was moved to another section or the section can no longer be put back.</summary>
    public long? RemovedSectionId { get; set; }

    /// <summary>Where the task stands among the tasks of its section in this project, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>Whether the task's subtasks show under it on the project's Timeline.</summary>
    public bool IsExpanded { get; set; }

    /// <summary>Whether the project owned the task when it was deleted.</summary>
    public bool DidOwnTaskWhenProjectDeleted { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Project Project { get; set; } = null!;

    public Section? Section { get; set; }

    public RemovedSection? RemovedSection { get; set; }
}
