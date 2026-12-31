using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>What a change to a task's reviews did to its status, activity history and open Decision requests.</summary>
public sealed record ReviewTransition(
    WorkStatus PreviousStatus,
    WorkStatus Status,
    IReadOnlyList<ActivityChange> Activity,
    IReadOnlyList<DecisionRequest> WithdrawnRequests,
    TaskReviewState Reviews)
{
    /// <summary>Whether the task now waits on reviewers or a decider.</summary>
    public bool IsAwaited => Reviews.IsAwaited;

    /// <summary>Whether the change cancelled or withdrew what was asked, or set the status by hand.</summary>
    public bool IsCalledOff { get; init; }

    /// <summary>When the verdict was given that the change took the place of and without which the task had waited on; null for none.</summary>
    public DateTimeOffset? WaitedSince { get; init; }

    /// <summary>The hand-off the task returns along because the change approved its Work review or left nothing missing that the approval waited for; null when it stays.</summary>
    public ChainReturn? Return { get; init; }

    /// <summary>The ids of those told more of <paramref name="task" />, whose transition this is, than that something was handed over: its Requester that it is completed, unless it is a Milestone, and those with <paramref name="receiverIds" /> that it is back with them.</summary>
    public IReadOnlyCollection<long> IdsToldOtherwise(TaskItem task, IReadOnlyCollection<long> receiverIds) =>
        IsCompletionOf(task) && !task.IsMilestone && task.RequesterId is { } requesterId ? [.. receiverIds, requesterId] : receiverIds;

    /// <summary>Whether the change completed <paramref name="task" />, whose transition this is, or reached it as a Milestone.</summary>
    public bool IsCompletionOf(TaskItem task) => new StatusStep(PreviousStatus, task.Status).IsCompletion;
}
