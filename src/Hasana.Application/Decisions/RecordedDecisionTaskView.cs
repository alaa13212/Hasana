using Hasana.Domain.Tasks;

namespace Hasana.Application.Decisions;

/// <summary>A task a Recorded decision links; <c>Id</c> and <c>Name</c> are null for a task the reader may not read.</summary>
public sealed record RecordedDecisionTaskView(long? Id, string? Name, WorkStatus? Status = null)
{
    /// <summary>A linked task the reader may not read.</summary>
    public static RecordedDecisionTaskView Private { get; } = new(null, null);

    /// <summary>Whether the reader may not read the task.</summary>
    public bool IsPrivate => Name is null;

    /// <summary>The view of a linked <paramref name="task" /> the reader may read.</summary>
    public static RecordedDecisionTaskView From(TaskItem task) => new(task.Id, task.Name, task.Status);
}
