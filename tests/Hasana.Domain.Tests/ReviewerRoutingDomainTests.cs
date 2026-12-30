using Hasana.Domain.Reviews;

namespace Hasana.Domain.Tests;

public sealed class ReviewerRoutingDomainTests
{
    private const long MONA = 1;
    private const long SARA = 2;
    private const long OMAR = 3;
    private const long TEAM = 10;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Declining_never_auto_approves_when_too_few_reviewers_remain()
    {
        Deliverable single = DeliverableWith(new DeliverableTerms("Code", false, [SARA], [], ApprovalRule.All, null));
        single.Decline(SARA);
        Assert.Equal(ReviewOutcome.Pending, single.Outcome);

        Deliverable counted = DeliverableWith(new DeliverableTerms("Code", false, [SARA, OMAR], [], ApprovalRule.AtLeast, 2));
        counted.Rounds[0].Verdicts.Add(new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });
        counted.Decline(OMAR);
        Assert.Equal((ReviewOutcome.Pending, 2), (counted.Outcome, counted.ApprovalsNeeded));
    }

    [Fact]
    public void Unrouted_team_keeps_deliverable_pending_even_when_direct_reviewer_approves()
    {
        Deliverable deliverable = DeliverableWith(new DeliverableTerms("Code", false, [SARA], [], ApprovalRule.AnyOne, null, TEAM));
        deliverable.Rounds[0].Verdicts.Add(new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Assert.Equal(ReviewOutcome.Pending, deliverable.Outcome);
    }

    [Fact]
    public void Required_reviewers_cannot_decline_but_can_hand_off_their_required_slot()
    {
        Deliverable deliverable = DeliverableWith(new DeliverableTerms("Code", false, [SARA], [SARA], ApprovalRule.All, null));

        Assert.Equal(VerdictDenial.RequiredReviewerCannotDecline, deliverable.CheckDecline(SARA));
        Assert.Null(deliverable.CheckHand(SARA, OMAR));

        deliverable.Hand(new ReviewHandOff(SARA, OMAR, default));
        Assert.False(deliverable.IsReviewer(SARA));
        Assert.True(deliverable.Reviewers.Single(reviewer => reviewer.PersonId == OMAR).IsRequired);
    }

    [Fact]
    public void Handing_off_preserves_routed_team()
    {
        Deliverable deliverable = DeliverableWith(new DeliverableTerms("Code", false, [], [], ApprovalRule.All, null, TEAM));
        deliverable.Route(SARA);

        deliverable.Hand(new ReviewHandOff(SARA, OMAR, default));

        Assert.Equal(TEAM, deliverable.Reviewers.Single(reviewer => reviewer.PersonId == OMAR).TeamId);
    }

    [Fact]
    public void Decision_request_routing_clears_team_and_sets_decider()
    {
        DecisionRequest request = new();
        request.Ask(new DecisionTerms("Which way?", string.Empty, [], null, new ReviewDue(new DateOnly(2026, 12, 5), ReviewDue.DEFAULT_WORKING_DAYS), TEAM), new DecisionStart(MONA, NOW));

        Assert.Equal(ReviewActionDenial.RouteNotAllowed, request.CheckRoute(new ReviewViewer(SARA, false, false), OMAR));
        Assert.Equal(ReviewActionDenial.AuthorCannotDecide, request.CheckRoute(new ReviewViewer(SARA, false, false, true), MONA));
        Assert.Null(request.CheckRoute(new ReviewViewer(SARA, false, false, true), OMAR));

        request.Route(OMAR);
        Assert.Equal((OMAR, null), (request.CurrentRound.DeciderId, request.CurrentRound.TeamId));
    }

    private static Deliverable DeliverableWith(DeliverableTerms terms)
    {
        Deliverable deliverable = new();
        deliverable.Apply(terms);
        deliverable.Rounds.Add(new ReviewRound { Number = 1, AuthorId = MONA, SubmittedAt = NOW });
        return deliverable;
    }
}
