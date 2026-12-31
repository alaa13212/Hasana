using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

/// <summary>What a review and a round of questions show before the server answers.</summary>
public sealed class TaskShownAtOnceTests
{
    private static readonly PersonSummary OMAR = PersonSummary.Named(1, "Omar");
    private static readonly PersonSummary LINA = PersonSummary.Named(2, "Lina");
    private static readonly PersonSummary YUSUF = PersonSummary.Named(3, "Yusuf");
    private static readonly DateTimeOffset NOW = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ApprovalRule.All, ReviewOutcome.Pending)]
    [InlineData(ApprovalRule.AnyOne, ReviewOutcome.Approved)]
    public void An_approval_ends_the_review_only_when_its_rule_is_met(ApprovalRule rule, ReviewOutcome expected)
    {
        WorkReviewView answered = Review(rule).Changing(5, deliverable => deliverable.Answered(Given(Verdict.Approve)));

        Assert.Equal((expected, 1, false), (answered.Outcome, answered.Deliverables[0].Approvals, answered.Deliverables[0].CanAnswer));
        Assert.DoesNotContain(answered.Deliverables[0].WaitingOn, person => person.Id == OMAR.Id);
    }

    [Fact]
    public void An_objection_sends_the_work_back_and_a_comment_decides_nothing()
    {
        Assert.Equal(ReviewOutcome.ChangesRequested, Review(ApprovalRule.All).Changing(5, deliverable => deliverable.Answered(Given(Verdict.RequestChanges))).Outcome);
        Assert.Equal(ReviewOutcome.Rejected, Review(ApprovalRule.All).Changing(5, deliverable => deliverable.Answered(Given(Verdict.Reject))).Outcome);

        WorkReviewView commented = Review(ApprovalRule.All).Changing(5, deliverable => deliverable.Answered(Given(Verdict.Comment)));
        Assert.Equal((ReviewOutcome.Pending, true), (commented.Outcome, commented.Deliverables[0].CanAnswer));
    }

    [Fact]
    public void A_verdict_the_server_already_shows_is_not_shown_twice()
    {
        DeliverableView read = Review(ApprovalRule.All).Deliverables[0];
        VerdictView given = Given(Verdict.Comment);

        DeliverableView twice = read.Answered(given).Answered(given);

        Assert.Single(twice.Rounds[^1].Verdicts);
    }

    [Fact]
    public void Handing_and_declining_take_the_reader_off_and_asking_again_waits_for_everyone()
    {
        DeliverableView deliverable = Review(ApprovalRule.All).Deliverables[0] with { CanHand = true, CanDecline = true };

        DeliverableView handed = deliverable.HandedTo(YUSUF, OMAR.Id);
        Assert.Equal([LINA.Id, YUSUF.Id], handed.WaitingOn.Select(person => person.Id));
        DeliverableView declined = deliverable.Declined(ReviewDeclineView.By(OMAR, "On leave"));
        Assert.Equal([LINA.Id], declined.Reviewers.Select(reviewer => reviewer.Person.Id));
        Assert.Equal("On leave", Assert.Single(declined.Declines).Reason);
        Assert.Empty(declined.Changed(new DeliverableForm { ReviewerIds = [OMAR.Id, LINA.Id] }, new DeliverableAsking(5, YUSUF, NOW) { Reviewers = [OMAR, LINA] }).Declines);

        DeliverableView again = (deliverable with { CanResubmit = true, Outcome = ReviewOutcome.ChangesRequested, WaitingOn = [] }).Resubmitted(ReviewRoundView.Started(YUSUF, NOW));
        Assert.Equal((ReviewOutcome.Pending, 2, false), (again.Outcome, again.WaitingOn.Count, again.CanResubmit));
    }

    [Fact]
    public void A_person_asked_to_answer_questions_is_listed_once_and_leaves_when_asked_no_more()
    {
        WizardRoundSummary round = new WizardRoundSummary(7, "Checkout").Asking(LINA, true).Asking(OMAR, true).Asking(LINA, true);

        Assert.Equal(["Lina", "Omar"], round.People.Select(progress => progress.Person.Name));
        Assert.Equal(["Omar"], round.Asking(LINA, false).People.Select(progress => progress.Person.Name));
    }

    [Fact]
    public void Expected_deliverables_asked_about_join_the_review_and_follow_it_at_once()
    {
        ExpectedDeliverableView hero = new(3, "Hero", string.Empty, null, null) { Rights = new ExpectedRights { CanAsk = true } };
        DeliverableView standing = Named("Copy", 5);
        TaskDetail task = Bare() with { Review = WorkReviewView.Empty.Asking([standing]), Expected = new ExpectedDeliverablesView([hero, hero with { Id = 4, Name = "Logo" }], CanAdd: false) };
        (DeliverableView, long?)[] asked = [(Named("Hero", -1), 3), (Named("Notes", -2), null)];

        TaskDetail once = task.AskedToReview(asked, [5]);

        Assert.Equal([5, -1, -2], once.Review!.Deliverables.Select(deliverable => deliverable.Id));
        Assert.Equal([ExpectedState.InReview, ExpectedState.Missing], once.Expected.Items.Select(item => item.State));
        Assert.Equal((-1, false), (once.Expected.Items[0].DeliverableId!.Value, once.Expected.Items[0].Rights.CanAsk));
        Assert.Equal(3, once.AskedToReview(asked, [5]).Review!.Deliverables.Count);

        TaskDetail sentBack = once.Reviewed(-1, deliverable => deliverable with { Outcome = ReviewOutcome.ChangesRequested });
        Assert.Equal(ExpectedState.SentBack, sentBack.Expected.Items[0].State);
        Assert.Equal(ExpectedState.Missing, once.Reviewed(once.Review.Cancelled(OMAR)).Expected.Items[0].State);
    }

    [Fact]
    public void Several_without_a_name_join_the_review_at_once_beside_one_that_waits()
    {
        TaskDetail task = Bare() with { Review = WorkReviewView.Empty.Asking([Named(string.Empty, 5)]), Expected = new ExpectedDeliverablesView([new ExpectedDeliverableView(3, "Hero", string.Empty, null, null)], CanAdd: false) };

        TaskDetail asked = task.AskedToReview([(Named(string.Empty, -1), null), (Named(string.Empty, -2), null)], [5]);

        Assert.Equal([5, -1, -2], asked.Review!.Deliverables.Select(deliverable => deliverable.Id));
    }

    [Fact]
    public void An_item_asked_about_anew_takes_the_place_of_its_rejected_Deliverable()
    {
        DeliverableView rejected = Named("Hero", 5) with { Outcome = ReviewOutcome.Rejected, IsPending = false };
        TaskDetail task = Bare() with { Review = WorkReviewView.Empty.With([rejected]), Expected = new ExpectedDeliverablesView([new ExpectedDeliverableView(3, "Hero", string.Empty, null, null) { DeliverableId = 5 }], CanAdd: false) };

        TaskDetail asked = task.AskedToReview([(Named("Hero", 5), 3)], [5]);

        Assert.Equal(ReviewOutcome.Pending, Assert.Single(asked.Review!.Deliverables).Outcome);
        Assert.Equal(ExpectedState.InReview, asked.Expected.Items[0].State);
    }

    private static TaskDetail Bare() => new(1, 1, null, null, "Task", string.Empty, string.Empty, WorkStatus.InProgress, CanEdit: true, [], null, CanAssign: true, [], [], [], [], IsFollowing: false, CanAddToProject: true, TaskDependencies.None);

    private static DeliverableView Named(string name, long id) => DeliverableView.Asked(new DeliverableForm(), new DeliverableAsking(id, YUSUF, NOW) { Reviewers = [OMAR], Name = name });

    private static VerdictView Given(Verdict verdict) => VerdictView.Given(new VerdictForm { Verdict = verdict, Comment = "Darker" }, new VerdictGiving(OMAR, NOW));

    private static WorkReviewView Review(ApprovalRule rule) => WorkReviewView.Empty.Asking(
    [
        DeliverableView.Asked(new DeliverableForm { Rule = rule }, new DeliverableAsking(5, YUSUF, NOW) { Reviewers = [OMAR, LINA] }) with { CanAnswer = true },
    ]);
}
