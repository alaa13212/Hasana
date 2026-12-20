using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>
///     A task's Work review as its pane shows it: what its deliverables come to, whether it was withdrawn before it was decided, each
///     deliverable, and what the caller may do.
/// </summary>
public sealed record WorkReviewView(
    ReviewOutcome Outcome,
    bool IsWithdrawn,
    IReadOnlyList<DeliverableView> Deliverables,
    bool CanChange = false,
    bool CanCancel = false)
{
    /// <summary>The view of <paramref name="review" /> with what <paramref name="readout" /> read beside it.</summary>
    public static WorkReviewView From(WorkReview review, WorkReviewReadout readout) =>
        new(review.Outcome, review.IsWithdrawn, readout.Deliverables, readout.Rights.CanChange, readout.Rights.CanCancel);
}
