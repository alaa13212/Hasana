using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>How much of a task's activity a person has seen; nobody else is told.</summary>
[PrimaryKey(nameof(PersonId), nameof(TaskId))]
public sealed class TaskVisit
{
    public long PersonId { get; set; }

    public long TaskId { get; set; }

    /// <summary>When the latest entry they saw was made.</summary>
    public DateTimeOffset SeenUntil { get; set; }

    public Person Person { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;
}
