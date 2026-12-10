namespace Hasana.Domain.Tasks;

/// <summary>Where a task stands in its work.</summary>
public enum WorkStatus
{
    ToDo,

    InProgress,

    InReview,

    AwaitingDecision,

    ChangesRequested,

    ReviewRejected,

    /// <summary>The work is finished; closes the task.</summary>
    Done,

    /// <summary>The work will not be done; closes the task.</summary>
    Rejected,
}
