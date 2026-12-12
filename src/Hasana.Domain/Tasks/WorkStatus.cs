namespace Hasana.Domain.Tasks;

/// <summary>Where a task stands in its work.</summary>
public enum WorkStatus
{
    ToDo,

    InProgress,

    InReview,

    AwaitingDecision,

    /// <summary>A reviewer asked for changes; the task stays open for its assignee.</summary>
    ChangesRequested,

    /// <summary>A reviewer rejected the work; the task stays open for its assignee to rework or reject.</summary>
    ReviewRejected,

    /// <summary>The work is finished; closes the task.</summary>
    Done,

    /// <summary>A reviewer approved the work; closes the task.</summary>
    Approved,

    /// <summary>The work will not be done; closes the task.</summary>
    Rejected,
}
