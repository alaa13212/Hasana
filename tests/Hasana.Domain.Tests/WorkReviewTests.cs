using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Tests;

public sealed class WorkReviewTests
{
    private const long SARA = 1;
    private const long OMAR = 2;
    private const long HUDA = 3;
    private const long STRANGER = 9;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ApprovalRule.All, 3, null, 3)]
    [InlineData(ApprovalRule.AnyOne, 3, null, 1)]
    [InlineData(ApprovalRule.AtLeast, 3, 2, 2)]
    [InlineData(ApprovalRule.AtLeast, 1, 2, 1)]
    public void The_approval_rule_says_how_many_Approves_are_needed(ApprovalRule rule, int reviewers, int? asked, int needed) =>
        Assert.Equal(needed, VerdictRule.ApprovalsNeeded(new ApprovalTerms(rule, reviewers, asked)));

    [Theory]
    [InlineData(ReviewOutcome.Pending)]
    [InlineData(ReviewOutcome.Pending, Verdict.Approve)]
    [InlineData(ReviewOutcome.Pending, Verdict.Comment, Verdict.Comment)]
    [InlineData(ReviewOutcome.Pending, Verdict.Approve, Verdict.Comment)]
    [InlineData(ReviewOutcome.Approved, Verdict.Approve, Verdict.Approve)]
    [InlineData(ReviewOutcome.ChangesRequested, Verdict.RequestChanges)]
    [InlineData(ReviewOutcome.ChangesRequested, Verdict.Approve, Verdict.Approve, Verdict.RequestChanges)]
    [InlineData(ReviewOutcome.Rejected, Verdict.Reject)]
    [InlineData(ReviewOutcome.Rejected, Verdict.RequestChanges, Verdict.Reject)]
    [InlineData(ReviewOutcome.Rejected, Verdict.Reject, Verdict.RequestChanges, Verdict.Approve, Verdict.Approve)]
    public void A_Reject_outranks_Request_changes_which_outranks_the_approval_rule(ReviewOutcome outcome, params Verdict[] verdicts) =>
        Assert.Equal(outcome, VerdictRule.Decide(verdicts, approvalsNeeded: 2));

    [Theory]
    [InlineData(ReviewOutcome.Pending, WorkStatus.InReview)]
    [InlineData(ReviewOutcome.Approved, WorkStatus.Approved)]
    [InlineData(ReviewOutcome.ChangesRequested, WorkStatus.ChangesRequested)]
    [InlineData(ReviewOutcome.Rejected, WorkStatus.ReviewRejected)]
    public void Each_outcome_has_its_task_status(ReviewOutcome outcome, WorkStatus status) => Assert.Equal(status, VerdictRule.StatusOf(outcome));

    [Fact]
    public void The_task_takes_a_new_status_only_when_the_outcome_changes()
    {
        WorkReview review = Requested(ApprovalRule.All, SARA, OMAR, HUDA);

        Assert.Null(Answer(review, (SARA, Verdict.Comment)));
        Assert.Null(Answer(review, (SARA, Verdict.Approve)));
        Assert.Equal(WorkStatus.ChangesRequested, Answer(review, (OMAR, Verdict.RequestChanges)));
        Assert.Equal(WorkStatus.ReviewRejected, Answer(review, (HUDA, Verdict.Reject)));
    }

    [Fact]
    public void An_objection_after_enough_Approves_sends_the_work_back()
    {
        WorkReview review = Requested(ApprovalRule.AnyOne, SARA, OMAR);

        Assert.Equal(WorkStatus.Approved, Answer(review, (SARA, Verdict.Approve)));
        Assert.Equal(WorkStatus.ChangesRequested, Answer(review, (OMAR, Verdict.RequestChanges)));
    }

    [Fact]
    public void Each_round_re_requests_the_same_reviewers_and_keeps_earlier_verdicts()
    {
        WorkReview review = Requested(ApprovalRule.All, SARA, OMAR);
        Answer(review, (SARA, Verdict.RequestChanges));

        Assert.False(review.IsPending);
        Deliverable deliverable = review.Deliverables[0];
        review.Submit(deliverable, new RoundStart(STRANGER, NOW, ShouldKeepApprovals: false));

        Assert.Equal((2, ReviewOutcome.Pending, true), (deliverable.CurrentRound.Number, review.Outcome, review.IsPending));
        Assert.Equal([SARA, OMAR], deliverable.WaitingOn);
        Assert.Equal([Verdict.RequestChanges], deliverable.Rounds[0].Verdicts.Select(verdict => verdict.Kind));
    }

    [Fact]
    public void A_return_that_stops_an_earlier_Approve_counting_changes_where_the_review_stands()
    {
        WorkReview review = Requested(ApprovalRule.All, SARA, OMAR);
        Answer(review, (SARA, Verdict.Approve));
        Answer(review, (OMAR, Verdict.RequestChanges));
        review.Submit(review.Deliverables[0], new RoundStart(STRANGER, NOW, ShouldKeepApprovals: true));
        Answer(review, (OMAR, Verdict.Approve));
        Assert.Equal(ReviewState.Approved, review.State);

        review.Approve(new ChainReturn(1, STRANGER, 1, new HashSet<long> { SARA }), NOW);

        Assert.Equal(ReviewState.Waiting, review.State);
    }

    [Theory]
    [InlineData(STRANGER, 1, Verdict.Approve, VerdictDenial.NotAReviewer)]
    [InlineData(OMAR, 0, Verdict.Approve, VerdictDenial.RoundOver)]
    [InlineData(SARA, 1, Verdict.Reject, VerdictDenial.AlreadyAnswered)]
    [InlineData(SARA, 1, Verdict.Comment, null)]
    [InlineData(OMAR, 1, Verdict.Approve, null)]
    public void Only_a_reviewer_of_the_current_round_answers_it_and_decides_once(long person, int round, Verdict verdict, VerdictDenial? denial)
    {
        WorkReview review = Requested(ApprovalRule.All, SARA, OMAR);
        Answer(review, (SARA, Verdict.Approve));

        Assert.Equal(denial, review.Deliverables[0].Check(new VerdictAttempt(person, verdict, round, 0)));
    }

    [Theory]
    [InlineData(null, WorkStatus.ToDo, true)]
    [InlineData(null, WorkStatus.Done, true)]
    [InlineData(Verdict.Approve, WorkStatus.InProgress, true)]
    [InlineData(Verdict.RequestChanges, WorkStatus.InProgress, false)]
    [InlineData(Verdict.Reject, WorkStatus.ToDo, false)]
    [InlineData(Verdict.Reject, WorkStatus.Rejected, true)]
    [InlineData(Verdict.RequestChanges, WorkStatus.Done, true)]
    public void A_status_set_by_hand_ends_the_round_unless_the_work_was_sent_back_and_stays_open(Verdict? answered, WorkStatus status, bool isEnded)
    {
        WorkReview review = Requested(ApprovalRule.AnyOne, SARA, OMAR);
        if (answered is { } verdict)
            Answer(review, (SARA, verdict));

        review.SetByHand(status, NOW);

        Assert.Equal(isEnded, review.Deliverables[0].IsOver);
        Assert.Equal(isEnded ? VerdictDenial.RoundOver : null, review.Deliverables[0].Check(new VerdictAttempt(OMAR, Verdict.Approve, 1, 0)));
    }

    [Theory]
    [InlineData(new long[0], ApprovalRule.All, null, ReviewRequestDenial.NoReviewers)]
    [InlineData(new[] { SARA, SARA }, ApprovalRule.All, null, ReviewRequestDenial.ReviewerTwice)]
    [InlineData(new[] { SARA, STRANGER }, ApprovalRule.All, null, ReviewRequestDenial.AuthorReviews)]
    [InlineData(new[] { SARA, OMAR }, ApprovalRule.AtLeast, null, ReviewRequestDenial.ApprovalCount)]
    [InlineData(new[] { SARA, OMAR }, ApprovalRule.AtLeast, 0, ReviewRequestDenial.ApprovalCount)]
    [InlineData(new[] { SARA, OMAR }, ApprovalRule.AtLeast, 3, ReviewRequestDenial.ApprovalCount)]
    [InlineData(new[] { SARA, OMAR }, ApprovalRule.AtLeast, 2, null)]
    [InlineData(new[] { SARA }, ApprovalRule.AnyOne, null, null)]
    public void A_request_names_each_reviewer_once_never_the_Author_and_asks_for_no_more_Approves_than_reviewers(
        long[] reviewers, ApprovalRule rule, int? asked, ReviewRequestDenial? denial) =>
        Assert.Equal(denial, VerdictRule.Check(new ReviewRequest(STRANGER, reviewers, rule, asked)));

    [Theory]
    [InlineData(TeamRole.Guest, TeamRight.None, false)]
    [InlineData(TeamRole.Guest, TeamRight.Dispatch, true)]
    [InlineData(TeamRole.Member, TeamRight.WorkOnProjects, true)]
    [InlineData(null, TeamRight.None, true)]
    public void A_Guest_of_the_team_never_reviews_unless_they_lead_or_dispatch_it_from_above(TeamRole? role, TeamRight rights, bool canReview) =>
        Assert.Equal(canReview, VerdictRule.MayReview(new TeamRights(role, rights)));

    private static WorkReview Requested(ApprovalRule rule, params long[] reviewers)
    {
        WorkReview review = new();
        review.Add(Asked(rule, reviewers), new RoundStart(STRANGER, NOW, ShouldKeepApprovals: false));
        return review;
    }

    private static Deliverable Asked(ApprovalRule rule, params long[] reviewers) =>
        new() { Rule = rule, Reviewers = reviewers.Select(id => new ReviewReviewer { PersonId = id }).ToList() };

    /// <summary>Gives a verdict on the first deliverable and returns the status the task takes, or null when it keeps its own.</summary>
    private static WorkStatus? Answer(WorkReview review, (long Person, Verdict Verdict) answer)
    {
        WorkStatus before = review.StatusWhen(isCompletedByApproval: true);
        review.Answer(review.Deliverables[0], new ReviewVerdict { ReviewerId = answer.Person, Kind = answer.Verdict, At = NOW });
        WorkStatus after = review.StatusWhen(isCompletedByApproval: true);
        return after == before ? null : after;
    }
}
