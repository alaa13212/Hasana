using Hasana.Domain.Reviews;

namespace Hasana.Domain.Tests;

public sealed class ReviewProgressTests
{
    private const long AUTHOR = 1;
    private const long SARA = 2;
    private const long OMAR = 3;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_review_counts_the_approved_among_its_deliverables_that_are_not_optional()
    {
        WorkReview review = new();
        Deliverable design = AddDeliverable(review, new DeliverableTerms("Design", false, [SARA], [], ApprovalRule.All, null));
        Deliverable copy = AddDeliverable(review, new DeliverableTerms("Copy", false, [OMAR], [], ApprovalRule.All, null));
        Deliverable bonus = AddDeliverable(review, new DeliverableTerms("Bonus", true, [SARA], [], ApprovalRule.All, null));

        Assert.Equal((0, 2), ProgressOf(review));

        review.Answer(bonus, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        Assert.Equal((0, 2), ProgressOf(review));

        review.Answer(design, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        Assert.Equal((1, 2), ProgressOf(review));

        review.Answer(copy, new ReviewVerdict { ReviewerId = OMAR, Kind = Verdict.RequestChanges, At = NOW });
        Assert.Equal((1, 2), ProgressOf(review));

        review.Submit(copy, new RoundStart(AUTHOR, NOW.AddHours(1), ShouldKeepApprovals: false));
        review.Answer(copy, new ReviewVerdict { ReviewerId = OMAR, Kind = Verdict.Approve, At = NOW.AddHours(2) });
        Assert.Equal((2, 2), ProgressOf(review));

        review.TakeBack(design, SARA);
        Assert.Equal((1, 2), ProgressOf(review));
    }

    [Fact]
    public void Setting_a_deliverable_aside_or_taking_it_up_updates_the_counts()
    {
        WorkReview review = new();
        Deliverable first = AddDeliverable(review, new DeliverableTerms("First", false, [SARA], [], ApprovalRule.All, null));
        Deliverable second = AddDeliverable(review, new DeliverableTerms("Second", false, [OMAR], [], ApprovalRule.All, null));
        review.Answer(first, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        review.SetAside(second, NOW.AddMinutes(10));
        Assert.Equal((1, 1), ProgressOf(review));

        review.TakeUp(second);
        Assert.Equal((1, 2), ProgressOf(review));

        review.Remove(second);
        Assert.Equal((1, 1), ProgressOf(review));
    }

    private static (int Approved, int Needed) ProgressOf(WorkReview review) => (review.ApprovedDeliverableCount, review.NeededDeliverableCount);

    private static Deliverable AddDeliverable(WorkReview review, DeliverableTerms terms)
    {
        Deliverable deliverable = new();
        deliverable.Apply(terms);
        review.Add(deliverable, new RoundStart(AUTHOR, NOW, ShouldKeepApprovals: false));
        return deliverable;
    }
}
