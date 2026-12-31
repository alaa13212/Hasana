using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A deliverable of <paramref name="Task" />, as whose own work it counts: that of its Author, and of the assignee when it is <paramref name="Item" />, an Expected deliverable; null for none.</summary>
internal readonly record struct OwnWork(TaskItem Task, ExpectedDeliverable? Item)
{
    private long? AssigneeId => Item is null ? null : Task.AssigneeId;

    /// <summary>The ids of those whose own work it is, once the person with <paramref name="authorId" /> asks.</summary>
    public IReadOnlyList<long> OwnersWith(long authorId) => AssigneeId is { } assigneeId ? [authorId, assigneeId] : [authorId];

    /// <summary>Refuses when the assignee is among <paramref name="personIds" />, who are asked to approve it.</summary>
    public void RequireOthers(IReadOnlyCollection<long> personIds)
    {
        if (AssigneeId is { } assigneeId && personIds.Contains(assigneeId))
            throw new RefusedException(Refusal.AssigneeNotApprover);
    }
}
