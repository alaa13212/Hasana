using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>One link of a task's Request chain: an assignee who passed the task to another team.</summary>
[Index(nameof(TaskId))]
public sealed class HandOff : ITaskScoped
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who handed the task off.</summary>
    public long PersonId { get; set; }

    /// <summary>The id of the team they handed it off from; null once it is deleted.</summary>
    public long? TeamId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Person { get; set; } = null!;

    public Team? Team { get; set; }
}
