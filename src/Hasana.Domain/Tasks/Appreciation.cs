using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A person's Appreciation of a task.</summary>
[PrimaryKey(nameof(TaskId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class Appreciation : ITaskScoped
{
    public long TaskId { get; set; }

    public long PersonId { get; set; }

    public Celebration Celebration { get; set; }

    public DateTimeOffset GivenAt { get; set; }

    /// <summary>The id of the assignee the task had when it was given; null when it had none.</summary>
    public long? ThankedPersonId { get; set; }

    /// <summary>When it was played for the person it thanks, or counted as played; null until then and when it thanks nobody.</summary>
    public DateTimeOffset? SeenAt { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Person { get; set; } = null!;

    public Person? ThankedPerson { get; set; }
}
