using Hasana.Domain.Likes;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A person's Like of a task.</summary>
[PrimaryKey(nameof(TaskId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class TaskLike : ILike, ITaskScoped
{
    public long TaskId { get; set; }

    public long PersonId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
