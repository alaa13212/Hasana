using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class ReviewActionDenialExtensions
{
    /// <summary>Throws a <see cref="RefusedException" /> when <paramref name="denial" /> is present.</summary>
    public static void ThrowIfDenied(this ReviewActionDenial? denial)
    {
        if (denial is { } reason)
            throw new RefusedException(reason.ToRefusal());
    }

    /// <summary>The <see cref="Refusal" /> that <paramref name="denial" /> stands for.</summary>
    public static Refusal ToRefusal(this ReviewActionDenial denial) =>
        denial switch
        {
            ReviewActionDenial.ProjectChangeNotAllowed => Refusal.ProjectChangeNotAllowed,
            ReviewActionDenial.ClosedTaskNotReviewed => Refusal.ClosedTaskNotReviewed,
            ReviewActionDenial.ReviewRoundOver => Refusal.ReviewRoundOver,
            ReviewActionDenial.ReviewStillPending => Refusal.ReviewStillPending,
            ReviewActionDenial.AuthorCannotReview => Refusal.AuthorCannotReview,
            ReviewActionDenial.DecisionNotSentBack => Refusal.DecisionNotSentBack,
            ReviewActionDenial.DecisionNotWaiting => Refusal.DecisionNotWaiting,
            ReviewActionDenial.DecisionNotOpen => Refusal.DecisionNotOpen,
            ReviewActionDenial.AuthorCannotDecide => Refusal.AuthorCannotDecide,
            ReviewActionDenial.ReviewOrDecisionOpen => Refusal.ReviewOrDecisionOpen,
            ReviewActionDenial.StatusNotSetByHand => Refusal.StatusNotSetByHand,
            ReviewActionDenial.ClosedByReviewNotReopened => Refusal.ClosedByReviewNotReopened,
            ReviewActionDenial.RequiredDecisionOpen => Refusal.RequiredDecisionOpen,
            ReviewActionDenial.NotTeamRouted => Refusal.NotTeamRouted,
            ReviewActionDenial.RouteNotAllowed => Refusal.ReviewRouteNotAllowed,
            ReviewActionDenial.AlreadyReviewer => Refusal.AlreadyReviewer,
            ReviewActionDenial.RejectedWorkNotCompleted => Refusal.RejectedWorkNotCompleted,
            _ => throw new ArgumentOutOfRangeException(nameof(denial)),
        };
}
