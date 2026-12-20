using Hasana.Domain.Tasks;

namespace Hasana.Application.Decisions;

/// <summary>
///     A task a Recorded decision links, as the reader sees it: the task a merged one merged into, by name when the reader may read it;
///     <c>Id</c> and <c>Name</c> are null for a deleted task and for one the reader may not read.
/// </summary>
public sealed record RecordedDecisionTaskView(long? Id, string? Name, WorkStatus? Status = null, bool IsDeleted = false)
{
    /// <summary>A linked task the reader may not read.</summary>
    public static RecordedDecisionTaskView Private { get; } = new(null, null);

    /// <summary>A linked task that was deleted.</summary>
    public static RecordedDecisionTaskView Deleted { get; } = new(null, null, IsDeleted: true);

    /// <summary>Whether the reader may not read the task, which is not deleted.</summary>
    public bool IsPrivate => Name is null && !IsDeleted;

    /// <summary>Whether the reader sees no name for the task, as it is private or deleted.</summary>
    public bool IsHidden => Name is null;

    /// <summary>The view of a linked <paramref name="task" /> the reader may read.</summary>
    public static RecordedDecisionTaskView From(TaskItem task) => new(task.Id, task.Name, task.Status);
}
