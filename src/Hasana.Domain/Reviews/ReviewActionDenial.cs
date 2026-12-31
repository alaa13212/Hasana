namespace Hasana.Domain.Reviews;

/// <summary>Why a review, decision or manual status action is refused.</summary>
public enum ReviewActionDenial
{
    ProjectChangeNotAllowed,
    ClosedTaskNotReviewed,
    ReviewRoundOver,
    ReviewStillPending,
    AuthorCannotReview,
    AssigneeNotApprover,
    DecisionNotSentBack,
    DecisionNotWaiting,
    DecisionNotOpen,
    AuthorCannotDecide,
    ReviewOrDecisionOpen,
    StatusNotSetByHand,
    ClosedByReviewNotReopened,
    RequiredDecisionOpen,
    NotTeamRouted,
    RouteNotAllowed,
    AlreadyReviewer,
    RejectedWorkNotCompleted,
}
