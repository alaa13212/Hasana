using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Reviews;

/// <summary>The rules of a review: who is asked, how many Approves are needed, and what the verdicts of a round decide.</summary>
public static class VerdictRule
{
    /// <summary>How many Approves <paramref name="terms" /> need, never more than there are reviewers.</summary>
    public static int ApprovalsNeeded(ApprovalTerms terms) => terms.Rule switch
    {
        ApprovalRule.All => terms.ReviewerCount,
        ApprovalRule.AnyOne => 1,
        ApprovalRule.AtLeast => Math.Min(terms.ApprovalsAsked ?? terms.ReviewerCount, terms.ReviewerCount),
        _ => throw new ArgumentOutOfRangeException(nameof(terms)),
    };

    /// <summary>The outcome of a round's verdicts, in whatever order they came: a Reject outranks Request changes, which outranks the Approves.</summary>
    public static ReviewOutcome Decide(IReadOnlyCollection<Verdict> verdicts, int approvalsNeeded)
    {
        if (verdicts.Contains(Verdict.Reject))
            return ReviewOutcome.Rejected;

        if (verdicts.Contains(Verdict.RequestChanges))
            return ReviewOutcome.ChangesRequested;

        return verdicts.Count(verdict => verdict == Verdict.Approve) >= approvalsNeeded ? ReviewOutcome.Approved : ReviewOutcome.Pending;
    }

    /// <summary>The status a task takes when its review comes to <paramref name="outcome" />.</summary>
    public static WorkStatus StatusOf(ReviewOutcome outcome) => outcome switch
    {
        ReviewOutcome.Pending => WorkStatus.InReview,
        ReviewOutcome.Approved => WorkStatus.Approved,
        ReviewOutcome.ChangesRequested => WorkStatus.ChangesRequested,
        ReviewOutcome.Rejected => WorkStatus.ReviewRejected,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    /// <summary>Where an Expected deliverable stands whose Deliverable came to <paramref name="outcome" /> on a round that is over or not, as <paramref name="isOver" /> says.</summary>
    public static ExpectedState ExpectedStateOf(ReviewOutcome outcome, bool isOver) => outcome switch
    {
        ReviewOutcome.Pending => isOver ? ExpectedState.Missing : ExpectedState.InReview,
        ReviewOutcome.Approved => ExpectedState.Delivered,
        ReviewOutcome.ChangesRequested => ExpectedState.SentBack,
        ReviewOutcome.Rejected => ExpectedState.Missing,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    /// <summary>Why the request cannot be made, or null when it can.</summary>
    public static ReviewRequestDenial? Check(ReviewRequest request)
    {
        int slotCount = request.ReviewerIds.Count + (request.TeamId is not null ? 1 : 0);
        if (slotCount == 0)
            return ReviewRequestDenial.NoReviewers;

        if (request.ReviewerIds.Distinct().Count() != request.ReviewerIds.Count)
            return ReviewRequestDenial.ReviewerTwice;

        if (request.ReviewerIds.Contains(request.AuthorId))
            return ReviewRequestDenial.AuthorReviews;

        bool isCountWrong = request.Rule == ApprovalRule.AtLeast && !(request.ApprovalsAsked >= 1 && request.ApprovalsAsked <= slotCount);
        return isCountWrong ? ReviewRequestDenial.ApprovalCount : null;
    }

    /// <summary>Whether deliverables, each optional or not as <paramref name="areOptional" /> says, have one that holds their review up.</summary>
    public static bool HasRequired(IEnumerable<bool> areOptional) => areOptional.Any(isOptional => !isOptional);

    /// <summary>Why the deliverables cannot make up a review, or null when they can.</summary>
    public static ReviewRequestDenial? Check(IReadOnlyList<DeliverableTerms> deliverables)
    {
        if (!HasRequired(deliverables.Select(deliverable => deliverable.IsOptional)))
            return ReviewRequestDenial.NoRequiredDeliverable;

        List<DeliverableTerms> untyped = deliverables.Where(deliverable => !deliverable.IsTyped).ToList();
        return IsAnyTwice(untyped.Select(deliverable => deliverable.Name).Where(name => name.Length > 0))
            || IsAnyTwice(untyped.Where(deliverable => deliverable.Name.Length == 0).Select(deliverable => deliverable.Pull?.ToString()).OfType<string>())
                ? ReviewRequestDenial.DeliverableTwice
                : null;
    }

    /// <summary>Whether someone with <paramref name="reviewer" /> rights in a team reviews its work: anyone but its Guests, save those who lead or dispatch it from above.</summary>
    public static bool MayReview(TeamRights reviewer) => reviewer.Role != TeamRole.Guest || reviewer.Has(TeamRight.Dispatch);

    private static bool IsAnyTwice(IEnumerable<string> words) => words.GroupBy(word => word, StringComparer.OrdinalIgnoreCase).Any(same => same.Skip(1).Any());
}
