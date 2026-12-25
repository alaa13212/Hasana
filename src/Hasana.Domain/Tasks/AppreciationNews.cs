using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>When a person's Appreciation of a task last made the Inbox item of the assignee it thanks New; it outlasts the Appreciation.</summary>
[PrimaryKey(nameof(TaskId), nameof(GiverId), nameof(RecipientId))]
[Index(nameof(GiverId))]
[Index(nameof(RecipientId))]
public sealed class AppreciationNews : ITaskScoped
{
    public long TaskId { get; set; }

    public long GiverId { get; set; }

    public long RecipientId { get; set; }

    public DateTimeOffset ToldAt { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Giver { get; set; } = null!;

    public Person Recipient { get; set; } = null!;
}
