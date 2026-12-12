namespace Hasana.Domain.Reviews;

/// <summary>Why a review cannot be requested as asked.</summary>
public enum ReviewRequestDenial
{
    NoReviewers,

    ReviewerTwice,

    AuthorReviews,

    /// <summary>The number of Approves is missing, under 1 or over the number of reviewers.</summary>
    ApprovalCount,
}
