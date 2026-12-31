using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Tests;

/// <summary>What a deactivated reviewer or decider keeps from going on.</summary>
public sealed class StalledReviewTests
{
    private const long MONA = 1;
    private const long SARA = 2;
    private const long OMAR = 3;
    private const long LINA = 4;
    private const long TEAM = 10;

    private static readonly DateTimeOffset NOW = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ApprovalRule.All, null, false, null, false, true)]
    [InlineData(ApprovalRule.AnyOne, null, false, null, false, false)]
    [InlineData(ApprovalRule.AnyOne, null, true, null, false, true)]
    [InlineData(ApprovalRule.AtLeast, 2, false, null, false, true)]
    [InlineData(ApprovalRule.AtLeast, 1, false, null, false, false)]
    [InlineData(ApprovalRule.AtLeast, 2, false, TEAM, false, false)]
    [InlineData(ApprovalRule.All, null, false, null, true, false)]
    public void A_review_is_stalled_only_when_it_cannot_be_approved_without_the_deactivated_reviewer(ApprovalRule rule, int? approvals, bool isRequired, long? teamId, bool isOptional, bool isStalled)
    {
        (WorkReview review, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", isOptional, [SARA, OMAR], isRequired ? [SARA] : [], rule, approvals, teamId));

        Deactivate(deliverable, SARA);
        TaskReviewState state = new(review, [], IsCompletedByApproval: true);
        state.NoteAwaited();

        Assert.Equal([OMAR], deliverable.WaitingOn);
        Assert.Equal((isStalled, isStalled, !isStalled), (deliverable.IsStalled, state.IsStalled, state.IsWithReviewers));
        Assert.Equal([(SARA, false), (OMAR, true)], deliverable.Reviewers.Select(reviewer => (reviewer.PersonId, reviewer.IsAwaited)));
    }

    [Fact]
    public void An_Approve_given_before_its_reviewer_was_deactivated_still_counts()
    {
        (WorkReview review, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA, OMAR], [SARA], ApprovalRule.All, null));
        review.Answer(deliverable, new ReviewVerdict { ReviewerId = SARA, Kind = Verdict.Approve, At = NOW });

        Deactivate(deliverable, SARA);

        Assert.Equal((false, 1), (deliverable.IsStalled, deliverable.Approvals));
    }

    [Theory]
    [InlineData(ApprovalRule.All, null, true)]
    [InlineData(ApprovalRule.AnyOne, null, false)]
    [InlineData(ApprovalRule.AtLeast, 2, true)]
    public void A_reviewer_whose_own_work_it_became_stalls_it_as_a_deactivated_one_does(ApprovalRule rule, int? approvals, bool isStalled)
    {
        (WorkReview review, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA, OMAR], [], rule, approvals));
        TaskItem task = new() { Id = 1, Status = WorkStatus.InReview, AssigneeId = SARA };
        ExpectedDeliverable item = new();
        item.Ask(deliverable);
        TaskReviewState state = new(review, [], IsCompletedByApproval: true) { Expected = [item] };

        state.NoteAwaitedOn(task, NOW);
        Assert.Equal((isStalled, SARA), (deliverable.IsStalled, deliverable.OwningAssigneeId));
        Assert.Equal([OMAR], deliverable.WaitingOn);
        Assert.Equal(isStalled ? [new Stall(new Staller(SARA, IsAssignee: true), MONA)] : [], state.TakeStalls(task, []));

        (state with { Expected = [] }).NoteAwaitedOn(task, NOW);
        Assert.Equal((false, null), (deliverable.IsStalled, deliverable.OwningAssigneeId));
        Assert.Equal([SARA, OMAR], deliverable.WaitingOn);
    }

    [Theory]
    [InlineData(ApprovalRule.All, null, false, false)]
    [InlineData(ApprovalRule.AnyOne, null, false, true)]
    [InlineData(ApprovalRule.AnyOne, null, true, false)]
    [InlineData(ApprovalRule.AtLeast, 1, false, true)]
    [InlineData(ApprovalRule.AtLeast, 2, false, false)]
    public void What_the_assignee_stalls_needs_more_than_terms_that_fewer_would_approve(ApprovalRule rule, int? approvals, bool isEachRequired, bool isMore)
    {
        (_, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA, OMAR], [], ApprovalRule.All, null));
        Assert.Null(deliverable.StalledByAssignee);
        deliverable.NoteOwningAssignee(SARA);
        StalledRequest stalled = deliverable.StalledByAssignee!;

        Assert.Equal(isMore, stalled.IsMoreThan(new DeliverableTerms("Code", false, [OMAR, LINA], isEachRequired ? [OMAR, LINA] : [], rule, approvals)));
        Assert.True(stalled.IsMoreThan(new DeliverableTerms("Code", false, [], [], rule, approvals)));
    }

    [Fact]
    public void A_stall_is_told_once_to_each_of_the_Author_and_the_leads_until_the_person_is_back()
    {
        (WorkReview review, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA, OMAR], [], ApprovalRule.All, null));
        TaskItem task = new() { Id = 1, Status = WorkStatus.InReview };
        TaskReviewState state = new(review, [], IsCompletedByApproval: true);
        Assert.Empty(state.TakeStalls(task, [LINA]));

        Deactivate(deliverable, SARA);
        Assert.Equal([new Stall(new Staller(SARA), MONA)], state.TakeStalls(task, [LINA]));
        Assert.Empty(state.TakeStalls(task, [LINA]));

        deliverable.Reviewers.Single(reviewer => reviewer.PersonId == SARA).Person.DeactivatedAt = null;
        Assert.Empty(state.TakeStalls(task, [LINA]));
        Deactivate(deliverable, SARA);
        Assert.Equal([new Stall(new Staller(SARA), MONA)], state.TakeStalls(task, [LINA]));

        deliverable.CurrentRound.Author = new Person { Id = MONA, DeactivatedAt = NOW };
        Assert.Empty(state.TakeStalls(task, []));
        Assert.Equal([new Stall(new Staller(SARA), LINA)], state.TakeStalls(task, [LINA]));
        Assert.Equal([new Stall(new Staller(SARA), OMAR)], state.TakeStalls(task, [OMAR]));
        Assert.Empty(state.TakeStalls(task, [LINA, OMAR]));
        deliverable.CurrentRound.Author.DeactivatedAt = null;
        Assert.Empty(state.TakeStalls(task, [LINA]));
    }

    [Fact]
    public void A_stand_in_takes_the_place_of_the_Required_reviewer_while_they_may_review_and_the_project_requires_them()
    {
        (_, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA], [SARA], ApprovalRule.All, null));
        deliverable.Hand(new ReviewHandOff(SARA, OMAR, NOW) { RequiredIds = [SARA] });

        ReviewRequirement both = new([SARA], new HashSet<long> { SARA, OMAR });
        Assert.Equal([OMAR], both.SeatsOn(deliverable, [MONA]));
        Assert.Equal([SARA], both.SeatsOn(null, [MONA]));
        Assert.Equal([SARA], new ReviewRequirement([SARA], new HashSet<long> { SARA }).SeatsOn(deliverable, [MONA]));
        Assert.Empty(new ReviewRequirement([], new HashSet<long>()).SeatsOn(deliverable, [MONA]));

        ReviewRequirement neither = new([SARA], new HashSet<long>());
        Assert.Empty(neither.SeatsOn(deliverable, [MONA]));
        Assert.Equal([SARA], neither.UnableOn(deliverable, MONA));
        Assert.Empty(new ReviewRequirement([SARA], new HashSet<long> { OMAR }).UnableOn(deliverable, MONA));
    }

    [Fact]
    public void A_review_handed_on_or_back_keeps_naming_the_Required_reviewer()
    {
        (_, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA], [SARA], ApprovalRule.All, null));

        deliverable.Hand(new ReviewHandOff(SARA, OMAR, NOW) { RequiredIds = [SARA] });
        deliverable.Hand(new ReviewHandOff(OMAR, TEAM, NOW) { RequiredIds = [SARA] });
        Assert.Equal((TEAM, SARA, true), (deliverable.Reviewers[0].PersonId, Assert.Single(deliverable.Reviewers[0].StandsInForIds), deliverable.Reviewers[0].IsRequired));

        deliverable.Hand(new ReviewHandOff(TEAM, SARA, NOW) { RequiredIds = [SARA] });
        Assert.Equal((SARA, 0, true), (deliverable.Reviewers[0].PersonId, deliverable.Reviewers[0].StandsInForIds.Count, deliverable.Reviewers[0].IsRequired));
    }

    [Fact]
    public void Whoever_takes_a_review_over_from_a_stand_in_who_is_required_too_stands_in_for_both()
    {
        (_, Deliverable deliverable) = AskedOfSaraAndOmar(new DeliverableTerms("Code", false, [SARA], [SARA], ApprovalRule.All, null));

        deliverable.Hand(new ReviewHandOff(SARA, OMAR, NOW) { RequiredIds = [SARA] });
        deliverable.Hand(new ReviewHandOff(OMAR, LINA, NOW) { RequiredIds = [SARA, OMAR] });

        Assert.Equal([SARA, OMAR], deliverable.Reviewers[0].StandsInForIds);
        Assert.Equal([LINA], new ReviewRequirement([SARA, OMAR], new HashSet<long> { SARA, OMAR, LINA }).SeatsOn(deliverable, [MONA]));
    }

    private static (WorkReview Review, Deliverable Deliverable) AskedOfSaraAndOmar(DeliverableTerms terms)
    {
        WorkReview review = new() { TaskId = 1 };
        Deliverable deliverable = new();
        deliverable.Apply(terms);
        review.Add(deliverable, new RoundStart(MONA, NOW, ShouldKeepApprovals: false));
        return (review, deliverable);
    }

    private static void Deactivate(Deliverable deliverable, long personId)
    {
        ReviewReviewer seat = deliverable.Reviewers.Single(reviewer => reviewer.PersonId == personId);
        seat.Person = new Person { Id = personId, DeactivatedAt = NOW };
    }
}
