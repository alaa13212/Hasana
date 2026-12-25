using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A person who stopped following a task by their own choice and has not chosen to follow it again.</summary>
[PrimaryKey(nameof(TaskId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class StoppedFollower : ITaskScoped
{
    public long TaskId { get; set; }

    public long PersonId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
