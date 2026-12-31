using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>Whose own work a deliverable of a task is while the person with <paramref name="AssigneeId" /> is assigned the task, null for nobody: its Author's, and the assignee's when it stands for an Expected deliverable.</summary>
public readonly record struct OwnWork(long? AssigneeId, bool IsExpected)
{
    /// <summary>The id of the assignee whose own work it is; null for none.</summary>
    public long? OwningAssigneeId => IsExpected ? AssigneeId : null;

    /// <summary>The own work that a deliverable of <paramref name="task" /> is which stands for <paramref name="item" />, null for no Expected deliverable.</summary>
    public OwnWork(TaskItem task, ExpectedDeliverable? item) : this(task.AssigneeId, item is not null)
    {
    }

    /// <summary>The ids of those whose own work it is, once the person with <paramref name="authorId" />, null for nobody yet, asks.</summary>
    public IReadOnlyList<long> OwnersWith(long? authorId) => new[] { authorId, OwningAssigneeId }.OfType<long>().ToList();
}
