namespace Hasana.Domain.Reviews;

/// <summary>Why a review, decision or manual status action is refused.</summary>
public enum ReviewActionDenial
{
    ClosedTaskNotReviewed,
    ReviewRoundOver,
    ReviewStillPending,
    AuthorCannotReview,
    DecisionNotSentBack,
    DecisionNotWaiting,
    DecisionNotOpen,
    AuthorCannotDecide,
    StatusSetByReview,
    RequiredDecisionOpen,
}
