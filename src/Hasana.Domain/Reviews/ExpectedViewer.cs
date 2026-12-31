namespace Hasana.Domain.Reviews;

/// <summary>Who does something with the Expected deliverables of a task: the id of the person, null when nobody is behind it, and whether they may write the list and change the task.</summary>
/// <param name="CanWrite">Whether they are of the asking side or dispatch the work of the task's team.</param>
public readonly record struct ExpectedViewer(long? PersonId, bool CanWrite, bool CanChangeTask, bool IsTaskClosed)
{
    /// <summary>Whether the review of the task closed it.</summary>
    public bool IsClosedByReview { get; init; }

    /// <summary>The id of the assignee of the task; null for nobody.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>Why they may not ask for the review of an Expected deliverable; null when they may.</summary>
    public ExpectedDenial? CheckAsk() => (this with { IsTaskClosed = IsTaskClosed && !IsClosedByReview }).CheckDeliver();

    /// <summary>Why they may not add an Expected deliverable; null when they may.</summary>
    public ExpectedDenial? CheckAdd() => !CanWrite ? ExpectedDenial.ListChangeNotAllowed : CheckOpen();

    /// <summary>Why they may not say what became of an Expected deliverable; null when they may.</summary>
    public ExpectedDenial? CheckDeliver() => !CanChangeTask ? ExpectedDenial.TaskChangeNotAllowed : CheckOpen();

    /// <summary>Why the list may not change for anybody; null when it may.</summary>
    public ExpectedDenial? CheckOpen() => IsTaskClosed ? ExpectedDenial.TaskClosed : null;
}
