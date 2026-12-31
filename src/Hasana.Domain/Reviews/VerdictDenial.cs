namespace Hasana.Domain.Reviews;

/// <summary>Why a verdict is not taken.</summary>
public enum VerdictDenial
{
    NotAReviewer,

    /// <summary>The round was followed by another, or ended by a status set by hand.</summary>
    RoundOver,

    /// <summary>The reviewer already approved, requested changes or rejected in this round, and did not ask to change that.</summary>
    AlreadyAnswered,

    /// <summary>An Approve, or any verdict of an agent, on work that changed after it was read.</summary>
    WorkChanged,

    /// <summary>A project rule requires this reviewer, so they cannot decline.</summary>
    RequiredReviewerCannotDecline,

    /// <summary>The person handed to is already reviewing this deliverable.</summary>
    AlreadyReviewer,

    /// <summary>The Author of the round cannot be handed the review.</summary>
    AuthorCannotReview,

    /// <summary>The deliverable stands for an Expected deliverable of a task assigned to the person who would review it or decline to.</summary>
    AssigneeNotApprover,

    /// <summary>The Review type the deliverable was asked with leaves Reject out.</summary>
    RejectNotOffered,

    /// <summary>The reviewer has no Approve or objection on the current round to change.</summary>
    NothingToChange,

    /// <summary>The verdict to change to is the one the reviewer gave.</summary>
    SameVerdict,

    /// <summary>The verdict to change is on a round that was followed by another.</summary>
    ChangedAfterNewRound,

    /// <summary>A person set the task's status by hand since the verdict to change.</summary>
    ChangedAfterStatusSet,

    /// <summary>The next copy of the repeating task was made since the verdict to change.</summary>
    ChangedAfterNextCopy,

    /// <summary>The approval to change gave the task back to the person who handed it off.</summary>
    ChangedAfterReturn,
}
