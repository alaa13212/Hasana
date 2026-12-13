namespace Hasana.Domain.Reviews;

/// <summary>Why a review cannot be requested as asked.</summary>
public enum ReviewRequestDenial
{
    NoReviewers,

    ReviewerTwice,

    AuthorReviews,

    /// <summary>The number of Approves is missing, under 1 or over the number of reviewers.</summary>
    ApprovalCount,

    /// <summary>Every deliverable is optional, or there is none.</summary>
    NoRequiredDeliverable,

    /// <summary>One of several deliverables has no name.</summary>
    UnnamedDeliverable,

    /// <summary>Two deliverables have the same name, case ignored.</summary>
    DeliverableTwice,
}
