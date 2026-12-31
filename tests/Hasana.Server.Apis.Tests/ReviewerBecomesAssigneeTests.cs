using Hasana.Application.Attachments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Jobs;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>What becomes of the review of an Expected deliverable while one of its reviewers is the assignee.</summary>
public sealed class ReviewerBecomesAssigneeTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    [Fact]
    public async Task The_assignee_is_neither_offered_nor_taken_when_a_review_is_routed()
    {
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, new DeliverableForm { ExpectedId = hero, Link = HERO, TeamId = Cast.EngineeringId });
        long asked = (await OnlyAsync()).Id;
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);

        Assert.Equal([Cast.Rami.Id], (await Cast.Rami.Reviews.GetRouteCandidatesAsync(Cast.TaskId, asked, Ct)).Select(person => person.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => RouteAsync(Cast.Omar));

        await RouteAsync(Cast.Rami);
        await AnswerAsync(Cast.Rami, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);

        Task RouteAsync(TestWorkspace.Member to) => Cast.Rami.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = asked, TargetId = to.Id }, Ct);
    }

    [Fact]
    public async Task The_assignee_is_neither_offered_nor_taken_when_a_review_is_handed_on()
    {
        await AskLinaAsync();
        long asked = (await OnlyAsync()).Id;
        Assert.Contains(Cast.Mona.Id, (await Cast.Lina.Reviews.GetHandCandidatesAsync(Cast.TaskId, asked, Ct)).Select(person => person.Id));
        await GiveToAsync(Cast.Mona);

        Assert.DoesNotContain(Cast.Mona.Id, (await Cast.Lina.Reviews.GetHandCandidatesAsync(Cast.TaskId, asked, Ct)).Select(person => person.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => HandAsync(Cast.Lina, Cast.Mona));
    }

    [Theory]
    [InlineData(Verdict.Approve)]
    [InlineData(Verdict.RequestChanges)]
    [InlineData(Verdict.Reject)]
    [InlineData(Verdict.Comment)]
    public async Task A_reviewer_who_became_the_assignee_can_neither_answer_nor_decline(Verdict verdict)
    {
        long hero = await AskLinaAsync();
        await GiveToAsync(Cast.Lina);

        DeliverableView seen = await OnlyAsync(Cast.Lina);
        Assert.Equal((false, false, false, true), (seen.CanAnswer, seen.CanChangeVerdict, seen.CanDecline, seen.CanHand));
        Assert.True(Assert.Single(seen.Reviewers).IsOwnWork);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => AnswerAsync(Cast.Lina, (hero, verdict)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => Cast.Lina.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = Cast.TaskId, DeliverableId = seen.Id, Comment = "Mine now" }, Ct));
        Assert.Equal(ExpectedState.InReview, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task An_objection_given_before_cannot_be_changed_by_the_assignee()
    {
        long hero = await SentBackAsync();
        await GiveToAsync(Cast.Lina);

        DeliverableView seen = await OnlyAsync(Cast.Lina);
        Assert.False(seen.CanChangeVerdict);
        ReviewRoundView round = seen.Rounds[^1];
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => Cast.Lina.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = Cast.TaskId, DeliverableId = seen.Id, Round = round.Number, Revision = round.Revision, Verdict = Verdict.Approve, IsChange = true }, Ct));
        Assert.Equal(ExpectedState.SentBack, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task The_Author_is_told_once_and_asks_somebody_else()
    {
        long hero = await AskLinaAsync();
        await GiveToAsync(Cast.Lina);
        await RecheckAsync();
        await RecheckAsync();

        DeliverableView stalled = await OnlyAsync();
        Assert.Equal((true, true, 0), (stalled.IsStalled, stalled.IsPending, stalled.WaitingOn.Count));
        InboxItemView told = Assert.Single(await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee));
        Assert.Equal("⁨Lina Haddad⁩ now has ⁨Sketch the hero⁩ and can’t approve it; ask somebody else", told.Text);
        Assert.Empty(await ToldAsync(Cast.Huda, NoticeKind.AskedPersonDeactivated));

        await ChangeAsync(Cast.Huda, Cast.Mona);

        DeliverableView asked = await OnlyAsync();
        Assert.Equal((false, Cast.Mona.Id), (asked.IsStalled, Assert.Single(asked.WaitingOn).Id));
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task The_assignee_asks_somebody_in_their_own_place()
    {
        long hero = await AskLinaAsync();
        await GiveToAsync(Cast.Lina);

        await TestWorkspace.AssertRefusedAsync(Refusal.AuthorCannotReview, () => ChangeAsync(Cast.Lina, Cast.Lina));
        await ChangeAsync(Cast.Lina, Cast.Mona);

        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task The_assignee_hands_their_review_to_a_teammate()
    {
        long hero = await AskLinaAsync();
        await GiveToAsync(Cast.Lina);

        await HandAsync(Cast.Lina, Cast.Mona);

        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Theory]
    [InlineData(Leaving.Assigned)]
    [InlineData(Leaving.HandedOff)]
    [InlineData(Leaving.Undone)]
    [InlineData(Leaving.Returned)]
    public async Task The_reviewer_answers_again_once_the_task_is_not_theirs(Leaving leaving)
    {
        long hero = await AskLinaAsync();
        AssignmentChangeResult given = await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = Cast.TaskId, PersonId = Cast.Lina.Id }, Ct);
        await RecheckAsync();
        Assert.True((await OnlyAsync()).IsStalled);

        await (leaving switch
        {
            Leaving.Assigned => GiveToAsync(Cast.Huda),
            Leaving.HandedOff => Cast.Lina.HandOffAsync(Cast.TaskId, Cast.EngineeringId),
            Leaving.Undone => Cast.Mona.Undo.UndoAsync(given.UndoToken!.Value, Ct),
            _ => Cast.Lina.ReturnAsync(Cast.TaskId, "Not mine"),
        });
        await RecheckAsync();

        DeliverableView back = await OnlyAsync(Cast.Lina);
        Assert.Equal((false, true, Cast.Lina.Id), (back.IsStalled, back.CanAnswer, Assert.Single(back.WaitingOn).Id));
        Assert.True(await IsAwaitedAsync(Cast.Lina));
        await AnswerAsync(hero, Verdict.Approve);
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task A_reviewer_who_claims_the_task_can_no_longer_answer()
    {
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, new DeliverableForm { ExpectedId = hero, Link = HERO, TeamId = Cast.EngineeringId });
        await Cast.Rami.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = (await OnlyAsync()).Id, TargetId = Cast.Omar.Id }, Ct);
        await Cast.Workspace.AllowClaimingAsync(Cast.EngineeringId);
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        Assert.True((await OnlyAsync(Cast.Omar)).CanAnswer);

        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Omar.Browser).ClaimAsync(Cast.TaskId, Ct);
        await RecheckAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => AnswerAsync(Cast.Omar, (hero, Verdict.Approve)));
        Assert.False(await IsAwaitedAsync(Cast.Omar));
        Assert.Single(await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee));
    }

    [Fact]
    public async Task Everywhere_a_review_is_waited_for_follows_the_assignee()
    {
        await Cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Cast.TaskId, new DateOnly(2027, 1, 20)), Ct);
        await AskLinaAsync();
        await AssertWaitedForAsync(true);

        await GiveToAsync(Cast.Lina);
        await RecheckAsync();
        await AssertWaitedForAsync(false);
        Assert.Equal([AskEnding.Settled], await EndingsAsync());

        await GiveToAsync(Cast.Huda);
        await RecheckAsync();
        await AssertWaitedForAsync(true);
        Assert.Equal([AskEnding.Settled, null], await EndingsAsync());
    }

    [Theory]
    [InlineData(ApprovalRule.AnyOne, null, false)]
    [InlineData(ApprovalRule.AtLeast, 1, false)]
    [InlineData(ApprovalRule.AtLeast, 2, true)]
    [InlineData(ApprovalRule.All, null, true)]
    public async Task The_review_goes_on_while_the_others_can_reach_the_approvals_needed(ApprovalRule rule, int? approvals, bool isStalled)
    {
        long hero = await AskLinaAndMonaAsync(rule, approvals);
        await GiveToAsync(Cast.Lina);

        DeliverableView waiting = await OnlyAsync();
        Assert.Equal((isStalled, Cast.Mona.Id), (waiting.IsStalled, Assert.Single(waiting.WaitingOn).Id));

        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(isStalled ? ExpectedState.InReview : ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task An_item_all_must_approve_is_never_approved_by_fewer_than_were_asked()
    {
        long hero = await AskLinaAndMonaAsync(ApprovalRule.All, null);
        await GiveToAsync(Cast.Lina);
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));

        await TestWorkspace.AssertRefusedAsync(Refusal.FewerApprovalsAsked, () => ChangeAsync(Cast.Huda, Cast.Mona));
        Assert.Equal(ExpectedState.InReview, (await ItemAsync(hero)).State);

        TestWorkspace.Member nora = await AddToArtAsync("Nora Aziz");
        await ChangeAsync(Cast.Huda, Cast.Mona, nora);
        await AnswerAsync(nora, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task An_approval_given_before_its_reviewer_became_the_assignee_still_counts()
    {
        long hero = await AskLinaAndMonaAsync(ApprovalRule.All, null);
        await AnswerAsync(hero, Verdict.Approve);
        await GiveToAsync(Cast.Lina);

        Assert.Equal((false, 1), ((await OnlyAsync()).IsStalled, (await OnlyAsync()).Approvals));
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task A_delivered_item_stays_delivered_when_its_approver_becomes_the_assignee()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero));
        await AnswerAsync(hero, Verdict.Approve);

        await GiveToAsync(Cast.Lina);
        await RecheckAsync();

        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
        Assert.Empty(await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee));
    }

    [Fact]
    public async Task A_Required_reviewer_is_not_required_on_an_item_of_their_own_task()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, RequiredReviewerIds = [Cast.Lina.Id] }, Ct);
        long hero = await ExpectLinkAsync("Hero");
        await GiveToAsync(Cast.Lina);

        await RequestAsync(Cast.Huda, Asked(hero, Cast.Mona.Id));

        Assert.Equal([Cast.Mona.Id], (await OnlyAsync()).Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task A_review_of_nothing_expected_is_still_answered_by_the_assignee()
    {
        await GiveToAsync(Cast.Huda);
        await RequestAsync(Cast.Huda, new DeliverableForm { ReviewerIds = [Cast.Lina.Id] });
        await GiveToAsync(Cast.Lina);
        await RecheckAsync();

        DeliverableView seen = await OnlyAsync(Cast.Lina);
        Assert.Equal((true, false), (seen.CanAnswer, seen.IsStalled));
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = seen.Id, Round = 1, Revision = seen.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct);
        Assert.Equal(ReviewOutcome.Approved, (await OnlyAsync()).Outcome);
    }

    [Fact]
    public async Task A_verdict_and_an_assignment_made_together_leave_the_item_delivered_or_waiting_for_somebody_else()
    {
        long hero = await AskLinaAsync();

        Refusal?[] answers = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => AnswerAsync(hero, Verdict.Approve)),
            TestWorkspace.OutcomeAsync(() => GiveToAsync(Cast.Lina)));
        await RecheckAsync();

        Assert.Null(answers[1]);
        Assert.Contains((answers[0], (await ItemAsync(hero)).State, (await OnlyAsync()).IsStalled), new (Refusal?, ExpectedState, bool)[]
        {
            (null, ExpectedState.Delivered, false),
            (Refusal.AssigneeNotApprover, ExpectedState.InReview, true),
        });
    }

    [Fact]
    public async Task A_second_reviewer_who_takes_the_task_over_is_told_of_in_place_of_the_first()
    {
        TestWorkspace.Member nora = await AddToArtAsync("Nora Aziz");
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Lina.Id, nora.Id, Cast.Mona.Id));

        await GiveToAsync(Cast.Lina);
        await RecheckAsync();
        await GiveToAsync(nora);
        await RecheckAsync();
        await RecheckAsync();

        Assert.Equal(["⁨Lina Haddad⁩", "⁨Nora Aziz⁩"], (await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee)).Select(told => told.Text.Split(" now has")[0]).Order());
        Assert.True((await OnlyAsync(Cast.Lina)).CanAnswer);
    }

    [Fact]
    public async Task A_lead_named_after_the_assignee_stalled_it_is_told_while_its_Author_is_deactivated()
    {
        await StallByMonaAsync();
        Assert.Single(await ToldAsync(Cast.Lina, NoticeKind.ReviewerBecameAssignee));

        TestWorkspace.Member nora = await AddToArtAsync("Nora Aziz");
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = nora.Id, Role = TeamRole.Lead }, Ct);
        await RecheckAsync();

        Assert.Single(await ToldAsync(nora, NoticeKind.ReviewerBecameAssignee));
        Assert.Single(await ToldAsync(Cast.Lina, NoticeKind.ReviewerBecameAssignee));
    }

    [Theory]
    [InlineData(ApprovalRule.All, null, ApprovalRule.AnyOne, null, false)]
    [InlineData(ApprovalRule.All, null, ApprovalRule.AtLeast, 1, false)]
    [InlineData(ApprovalRule.AtLeast, 2, ApprovalRule.AtLeast, 1, false)]
    [InlineData(ApprovalRule.AtLeast, 2, ApprovalRule.AnyOne, null, false)]
    [InlineData(ApprovalRule.All, null, ApprovalRule.AtLeast, 2, true)]
    [InlineData(ApprovalRule.AtLeast, 2, ApprovalRule.All, null, true)]
    public async Task A_stalled_item_is_never_made_to_need_fewer_approvals(ApprovalRule rule, int? approvals, ApprovalRule next, int? nextApprovals, bool isTaken)
    {
        TestWorkspace.Member nora = await AddToArtAsync("Nora Aziz");
        long hero = await AskLinaAndMonaAsync(rule, approvals);
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        await GiveToAsync(Cast.Lina);
        DeliverableForm change = new() { Id = (await OnlyAsync()).Id, Link = HERO, ReviewerIds = [Cast.Mona.Id, nora.Id], Rule = next, ApprovalsAsked = nextApprovals };

        Refusal? refused = await TestWorkspace.OutcomeAsync(() => Cast.Huda.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [change] }, Ct));

        Assert.Equal((isTaken ? null : Refusal.FewerApprovalsAsked, ExpectedState.InReview), (refused, (await ItemAsync(hero)).State));
    }

    [Fact]
    public async Task Several_tasks_given_to_a_reviewer_at_once_stall_what_they_reviewed()
    {
        await AskLinaAsync();
        long other = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Draw the logo");

        await Cast.Workspace.Server.Api<ISelectionService>(Cast.Lina.Browser).AssignAsync(new SelectionAssignmentForm { TaskIds = [Cast.TaskId, other], PersonId = Cast.Lina.Id }, Ct);
        await RecheckAsync();

        Assert.Equal((true, false), ((await OnlyAsync()).IsStalled, await IsAwaitedAsync(Cast.Lina)));
        Assert.Single(await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee));
    }

    [Fact]
    public async Task An_assignee_who_is_deactivated_keeps_stalling_it_and_is_told_of_once()
    {
        await AskLinaAsync();
        await GiveToAsync(Cast.Lina);
        await RecheckAsync();

        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Lina.Id, Ct);
        await RecheckAsync();

        DeliverableView stalled = await OnlyAsync();
        Assert.Equal((true, true), (stalled.IsStalled, Assert.Single(stalled.Reviewers).IsDeactivated));
        Assert.Equal((1, 0), ((await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee)).Count, (await ToldAsync(Cast.Huda, NoticeKind.AskedPersonDeactivated)).Count));
        await ChangeAsync(Cast.Huda, Cast.Mona);
        Assert.False((await OnlyAsync()).IsStalled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stale_Approve_of_the_new_assignee_counts_only_where_the_project_counts_stale_ones(bool isCounted)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCountStaleApprovals = isCounted }, Ct);
        long hero = await AskLinaAndMonaAsync(ApprovalRule.All, null);
        await AnswerAsync(hero, Verdict.Approve);
        DeliverableView approved = await OnlyAsync();
        await new AttachmentCalls(Cast.Workspace, Cast.Huda).UploadAsync(new AttachmentPlace { TaskId = Cast.TaskId, DeliverableId = approved.Id, Round = 1 }, "hero.png");

        await GiveToAsync(Cast.Lina);

        DeliverableView seen = await OnlyAsync();
        Assert.Equal((!isCounted, isCounted ? 1 : 0), (seen.IsStalled, seen.Approvals));
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        Assert.Equal(isCounted ? ExpectedState.Delivered : ExpectedState.InReview, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task A_stand_in_who_becomes_the_assignee_stalls_it_until_somebody_else_is_asked()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, RequiredReviewerIds = [Cast.Lina.Id] }, Ct);
        long hero = await AskLinaAsync();
        await HandAsync(Cast.Lina, Cast.Mona);
        await GiveToAsync(Cast.Mona);

        Assert.True((await OnlyAsync()).IsStalled);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotApprover, () => AnswerAsync(Cast.Mona, (hero, Verdict.Approve)));

        await ChangeAsync(Cast.Huda, Cast.Lina);
        ReviewerView back = Assert.Single((await OnlyAsync()).Reviewers);
        Assert.Equal((Cast.Lina.Id, true), (back.Person.Id, back.IsRequired));
        await AnswerAsync(hero, Verdict.Approve);
        Assert.Equal(ExpectedState.Delivered, (await ItemAsync(hero)).State);
    }

    [Fact]
    public async Task An_item_filled_with_a_Deliverable_that_waits_for_the_assignee_is_stalled()
    {
        await GiveToAsync(Cast.Huda);
        long link = await LinkKindAsync();
        await RequestAsync(Cast.Huda, new DeliverableForm { KindId = link, Name = "Hero", Link = HERO, ReviewerIds = [Cast.Lina.Id] });
        await GiveToAsync(Cast.Lina);
        Assert.Equal((false, true), ((await OnlyAsync()).IsStalled, (await OnlyAsync(Cast.Lina)).CanAnswer));
        long hero = await ExpectAsync(new ExpectedDeliverableForm { Name = "Hero", KindId = link });

        await Expected(Cast.Lina).HandOverAsync(new HandOverForm(KeyOf(hero), DeliverableId: (await OnlyAsync()).Id), Ct);
        await RecheckAsync();

        DeliverableView seen = await OnlyAsync(Cast.Lina);
        Assert.Equal((ExpectedState.InReview, true, false), ((await ItemAsync(hero)).State, seen.IsStalled, seen.CanAnswer));
        Assert.Single(await ToldAsync(Cast.Huda, NoticeKind.ReviewerBecameAssignee));
    }

    /// <summary>Has Huda, who is deactivated then, ask Mona to approve an item of the task Mona is given.</summary>
    private async Task StallByMonaAsync()
    {
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Mona.Id));
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Huda.Id, Ct);
        await RecheckAsync();
    }

    private Task<TestWorkspace.Member> AddToArtAsync(string name) => Cast.Workspace.AddPersonToAsync(name, (Cast.ArtId, TeamRole.Member));

    /// <summary>Has Huda ask Lina to approve the one item expected, and gives its id.</summary>
    private async Task<long> AskLinaAsync()
    {
        long hero = await ExpectLinkAsync("Hero");
        await AskAsync(Asked(hero));
        return hero;
    }

    private async Task<long> AskLinaAndMonaAsync(ApprovalRule rule, int? approvals)
    {
        long hero = await ExpectLinkAsync("Hero");
        DeliverableForm both = Asked(hero, Cast.Lina.Id, Cast.Mona.Id);
        both.Rule = rule;
        both.ApprovalsAsked = approvals;
        await RequestAsync(Cast.Huda, both);
        return hero;
    }

    private Task GiveToAsync(TestWorkspace.Member member) => Cast.Mona.AssignAsync(Cast.TaskId, member.Id);

    private async Task HandAsync(TestWorkspace.Member from, TestWorkspace.Member to) =>
        await from.Reviews.HandAsync(new HandReviewForm { TaskId = Cast.TaskId, DeliverableId = (await OnlyAsync()).Id, TargetId = to.Id }, Ct);

    /// <summary>Has <paramref name="member" /> change whom the item is asked of to <paramref name="reviewers" />.</summary>
    private async Task ChangeAsync(TestWorkspace.Member member, params TestWorkspace.Member[] reviewers)
    {
        DeliverableForm form = new() { Id = (await OnlyAsync()).Id, Link = HERO, ReviewerIds = [.. reviewers.Select(reviewer => reviewer.Id)] };
        await member.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [form] }, Ct);
    }

    private Task<DeliverableView> OnlyAsync() => OnlyAsync(Cast.Mona);

    private async Task<DeliverableView> OnlyAsync(TestWorkspace.Member reader) => Assert.Single((await reader.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables);

    /// <summary>Runs every queued recheck of open reviews.</summary>
    private async Task RecheckAsync()
    {
        using DueJobs jobs = new(Cast.Workspace.Server, JobRunner<RecheckReviews>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }

    /// <summary>Checks that Lina is waited for in the Inbox, in My Tasks and in the team's Intake, and that the Due date is paused, or none of these.</summary>
    private async Task AssertWaitedForAsync(bool isWaited)
    {
        IntakeGroup art = Assert.Single(await Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = Cast.ArtId }, Ct));
        bool isOpenInInbox = (await ToldAsync(Cast.Lina, NoticeKind.ReviewRequested)).Any(item => !item.Standing.IsSettled);
        Assert.Equal(
            (isWaited, isWaited, isWaited ? 1 : 0, isWaited),
            (isOpenInInbox, await IsAwaitedAsync(Cast.Lina), art.Members!.Single(member => member.Member.Id == Cast.Lina.Id).ReviewsWaiting, (await DetailAsync()).Pause is not null));
    }

    /// <summary>Whether My Tasks of <paramref name="member" /> says they owe a review.</summary>
    private async Task<bool> IsAwaitedAsync(TestWorkspace.Member member)
    {
        MyTasks mine = await Cast.Workspace.Server.Api<IMyWorkService>(member.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct);
        return mine.YourMove.SelectMany(row => row.Owed).Any(owed => owed.Kind == OwedKind.Review);
    }

    /// <summary>How each time Lina was asked ended, the first first; null while it is open.</summary>
    private async Task<IReadOnlyList<AskEnding?>> EndingsAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.Server.OpenDatabase();
        return db.RoundAsks.Where(ask => ask.TaskId == Cast.TaskId && ask.PersonId == Cast.Lina.Id).OrderBy(ask => ask.Id).Select(ask => ask.Ending).ToList();
    }

    /// <summary>How a task leaves Lina once it was given to them.</summary>
    public enum Leaving
    {
        Assigned,
        HandedOff,
        Undone,
        Returned,
    }
}
