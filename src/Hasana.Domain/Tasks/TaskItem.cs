using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task in a project, or a subtask of another task.</summary>
[Index(nameof(ProjectId), nameof(SectionId), nameof(Position))]
[Index(nameof(ParentId), nameof(Position))]
public sealed class TaskItem
{
    public const int MAX_NAME_LENGTH = 500;

    public const int MAX_DESCRIPTION_LENGTH = 100_000;

    public long Id { get; set; }

    /// <summary>The id of the project the task belongs to; a subtask belongs to its parent's project.</summary>
    public long ProjectId { get; set; }

    /// <summary>The id of the section the task sits in; null for a task in no section and for every subtask.</summary>
    public long? SectionId { get; set; }

    /// <summary>The id of the task this one is a subtask of; null for a task in a project's list.</summary>
    public long? ParentId { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The description as sanitised HTML.</summary>
    [StringLength(MAX_DESCRIPTION_LENGTH)] public string Description { get; set; } = string.Empty;

    public WorkStatus Status { get; set; }

    /// <summary>Where the task stands among the tasks of its section, or among its parent's subtasks, counting from 1.</summary>
    public int Position { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the task last reached Done or Rejected; null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>The id of the person the task is assigned to; null while it has no assignee.</summary>
    public long? AssigneeId { get; set; }

    public Project Project { get; set; } = null!;

    public Person? Assignee { get; set; }

    public Section? Section { get; set; }

    public TaskItem? Parent { get; set; }

    /// <summary>Whether the status closes the task.</summary>
    public bool IsClosed => Status is WorkStatus.Done or WorkStatus.Rejected;

    /// <summary>Sets the status, noting <paramref name="now" /> as the close time when the task becomes closed and clearing it when it reopens.</summary>
    public void SetStatus(WorkStatus status, DateTimeOffset now)
    {
        bool isAlreadyClosed = IsClosed;
        Status = status;
        if (!IsClosed)
            ClosedAt = null;
        else if (!isAlreadyClosed)
            ClosedAt = now;
    }
}
