using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Reviews;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class InboxItemStandingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _engLead = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", _art), "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Decision_items_carry_each_rounds_question_due_date_and_settled_state_across_views()
    {
        DateOnly roundOneDue = new(2026, 12, 16);
        DateOnly roundTwoDue = new(2026, 12, 21);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Ship flat or painted?", DeciderId = _sara.Id, AnswerBy = roundOneDue }, Ct);

        InboxItemView asked = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Ship flat or painted?", new InboxItemStanding(roundOneDue)), (asked.Asked, asked.Standing));

        await InboxOf(_sara).SnoozeAsync(new InboxRowPick(asked.Id, IsGroup: false), SnoozePeriod.OneDay);
        InboxItemView snoozed = Assert.Single(await InboxOf(_sara).GetSnoozedAsync(Ct));
        Assert.Equal(("Ship flat or painted?", new InboxItemStanding(roundOneDue)), (snoozed.Asked, snoozed.Standing));

        await InboxOf(_sara).ArchiveAsync(asked.Id);
        InboxItemView archived = Assert.Single(await InboxOf(_sara).GetArchivedAsync(Ct));
        Assert.Equal(("Ship flat or painted?", new InboxItemStanding(roundOneDue)), (archived.Asked, archived.Standing));
        await InboxOf(_sara).RestoreAsync(asked.Id);

        DecisionRequestView decision = Assert.Single((await _sara.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);
        await _sara.DecisionRequests.DecideAsync(new DecideForm
        {
            TaskId = _task,
            DecisionRequestId = decision.Id,
            Outcome = DecisionOutcome.RevisionAsked,
            Answer = "Add cost estimates.",
            Version = decision.Version,
        }, Ct);

        InboxItemView revisionNotice = Assert.Single(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.DecisionRevisionAsked, "Ship flat or painted?", default(InboxItemStanding)), (revisionNotice.Kind, revisionNotice.Asked, revisionNotice.Standing));

        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm
        {
            TaskId = _task,
            DecisionRequestId = decision.Id,
            Question = "Ship flat ($2k) or painted ($5k)?",
            DeciderId = _sara.Id,
            AnswerBy = roundTwoDue,
        }, Ct);

        IReadOnlyList<InboxItemView> saraItems = await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct);
        Assert.Equal(2, saraItems.Count);
        InboxItemView roundTwoItem = saraItems[0];
        InboxItemView roundOneItem = saraItems[1];
        Assert.Equal(("Ship flat ($2k) or painted ($5k)?", new InboxItemStanding(roundTwoDue)), (roundTwoItem.Asked, roundTwoItem.Standing));
        Assert.Equal(("Ship flat or painted?", new InboxItemStanding(IsSettled: true)), (roundOneItem.Asked, roundOneItem.Standing));

        decision = Assert.Single((await _sara.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);
        await _sara.DecisionRequests.DecideAsync(new DecideForm
        {
            TaskId = _task,
            DecisionRequestId = decision.Id,
            Outcome = DecisionOutcome.Answered,
            Answer = "Ship flat.",
            Version = decision.Version,
        }, Ct);

        InboxItemView decidedNotice = (await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct)).First(item => item.Kind == NoticeKind.DecisionMade);
        Assert.Equal(("Ship flat ($2k) or painted ($5k)?", default(InboxItemStanding)), (decidedNotice.Asked, decidedNotice.Standing));
        InboxItemView settledRoundTwo = (await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Single(item => item.Id == roundTwoItem.Id);
        Assert.Equal(("Ship flat ($2k) or painted ($5k)?", new InboxItemStanding(IsSettled: true)), (settledRoundTwo.Asked, settledRoundTwo.Standing));
    }

    [Fact]
    public async Task Team_decision_and_team_review_items_show_what_is_asked_and_settle_once_routed()
    {
        DateOnly decisionDue = new(2026, 12, 16);
        DateOnly reviewDue = new(2026, 12, 17);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Use SVG or PNG?", TeamId = _engineering, AnswerBy = decisionDue }, Ct);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Name = "Hero vector", TeamId = _engineering, DueDate = reviewDue }],
            Note = "Look at the cape first",
        }, Ct);

        IReadOnlyList<InboxItemView> teamItems = await InboxOf(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct);
        InboxItemView teamDecision = Assert.Single(teamItems, item => item.Kind == NoticeKind.TeamDecisionRequested);
        InboxItemView teamReview = Assert.Single(teamItems, item => item.Kind == NoticeKind.TeamReviewRequested);
        Assert.Equal(("Use SVG or PNG?", new InboxItemStanding(decisionDue)), (teamDecision.Asked, teamDecision.Standing));
        Assert.Equal(("Hero vector", new InboxItemStanding(reviewDue)), (teamReview.Asked, teamReview.Standing));

        Assert.Equal((null, "Look at the cape first"), (teamDecision.Note, teamReview.Note));

        TaskDetail detail = await _engLead.Tasks.GetTaskAsync(_task, Ct);
        await _engLead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = detail.DecisionRequests![0].Id, TargetId = _omar.Id }, Ct);
        await _engLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = detail.Review!.Deliverables[0].Id, TargetId = _omar.Id }, Ct);

        IReadOnlyList<InboxItemView> afterRouting = await InboxOf(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct);
        Assert.Equal(("Use SVG or PNG?", new InboxItemStanding(IsSettled: true)), (afterRouting.Single(item => item.Id == teamDecision.Id).Asked, afterRouting.Single(item => item.Id == teamDecision.Id).Standing));
        Assert.Equal(("Hero vector", new InboxItemStanding(IsSettled: true)), (afterRouting.Single(item => item.Id == teamReview.Id).Asked, afterRouting.Single(item => item.Id == teamReview.Id).Standing));

        IReadOnlyList<InboxItemView> omarItems = await InboxOf(_omar).GetItemsAsync(InboxQueue.ReviewsForMe, Ct);
        Assert.Equal("Use SVG or PNG?", omarItems.Single(item => item.Kind == NoticeKind.DecisionRequested).Asked);
        Assert.False(omarItems.Single(item => item.Kind == NoticeKind.DecisionRequested).Standing.IsSettled);
        Assert.Equal("Hero vector", omarItems.Single(item => item.Kind == NoticeKind.ReviewRequested).Asked);
        Assert.False(omarItems.Single(item => item.Kind == NoticeKind.ReviewRequested).Standing.IsSettled);
    }

    [Fact]
    public async Task Deliverables_submitted_together_show_the_soonest_waiting_and_advance_as_each_is_answered()
    {
        DateOnly sooner = new(2026, 12, 15);
        DateOnly later = new(2026, 12, 18);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables =
            [
                new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id], DueDate = later },
                new DeliverableForm { Name = "Mockup", ReviewerIds = [_sara.Id], DueDate = sooner },
            ],
        }, Ct);

        InboxItemView item = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Mockup", new InboxItemStanding(sooner, MoreCount: 1)), (item.Asked, item.Standing));

        TaskDetail detail = await _sara.Tasks.GetTaskAsync(_task, Ct);
        DeliverableView mockup = detail.Review!.Deliverables.Single(deliverable => deliverable.Name == "Mockup");
        DeliverableView copy = detail.Review.Deliverables.Single(deliverable => deliverable.Name == "Copy");
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = mockup.Id, Round = 1, Revision = 0, Verdict = Verdict.Approve }, Ct);

        InboxItemView afterFirst = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Copy", new InboxItemStanding(later)), (afterFirst.Asked, afterFirst.Standing));

        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = copy.Id, Round = 1, Revision = 0, Verdict = Verdict.Approve }, Ct);

        InboxItemView afterBoth = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(new InboxItemStanding(IsSettled: true), afterBoth.Standing);
    }

    [Fact]
    public async Task Reminders_sent_together_stay_one_item_and_advance_as_each_request_is_answered()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member sara = await workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch the hero");
        IInboxService saraInbox = workspace.Server.Api<IInboxService>(sara.Browser);
        DateOnly due = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime).AddDays(2);
        await mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "First question?", DeciderId = sara.Id, AnswerBy = due }, Ct);
        await mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Second question?", DeciderId = sara.Id, AnswerBy = due }, Ct);

        workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await workspace.Server.RunCheckAsync<ReviewReminderWorker>();

        InboxItemView reminder = Assert.Single(await saraInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct), item => item.Kind == NoticeKind.DecisionDueSoon);
        Assert.Equal(("First question?", new InboxItemStanding(due, MoreCount: 1)), (reminder.Asked, reminder.Standing));

        DecisionRequestView first = (await sara.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.Single(request => request.Rounds[0].Question == "First question?");
        await sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = first.Id, Outcome = DecisionOutcome.Answered, Answer = "Yes.", Version = first.Version }, Ct);

        InboxItemView afterFirst = (await saraInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Single(item => item.Id == reminder.Id);
        Assert.Equal(("Second question?", new InboxItemStanding(due)), (afterFirst.Asked, afterFirst.Standing));

        DecisionRequestView second = (await sara.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.Single(request => request.Rounds[0].Question == "Second question?");
        await mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = task, DecisionRequestId = second.Id }, Ct);

        InboxItemView afterWithdraw = (await saraInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Single(item => item.Id == reminder.Id);
        Assert.Equal(new InboxItemStanding(IsSettled: true), afterWithdraw.Standing);
    }

    [Fact]
    public async Task Owing_both_a_review_and_a_decision_on_one_task_shows_the_right_date_on_each_item()
    {
        DateOnly reviewDue = new(2026, 12, 16);
        DateOnly decisionDue = new(2026, 12, 22);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { ReviewerIds = [_sara.Id], DueDate = reviewDue }],
        }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Keep old banner?", DeciderId = _sara.Id, AnswerBy = decisionDue }, Ct);

        IReadOnlyList<InboxItemView> items = await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct);
        InboxItemView reviewItem = Assert.Single(items, item => item.Kind == NoticeKind.ReviewRequested);
        InboxItemView decisionItem = Assert.Single(items, item => item.Kind == NoticeKind.DecisionRequested);
        Assert.Equal((null, new InboxItemStanding(reviewDue)), (reviewItem.Asked, reviewItem.Standing));
        Assert.Equal(("Keep old banner?", new InboxItemStanding(decisionDue)), (decisionItem.Asked, decisionItem.Standing));
    }

    [Fact]
    public async Task Handing_on_or_cancelling_a_review_settles_the_reviewers_item()
    {
        DateOnly due = new(2026, 12, 16);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Name = "Layout", ReviewerIds = [_sara.Id], DueDate = due }],
        }, Ct);
        long deliverableId = (await _sara.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[0].Id;

        await _sara.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = deliverableId, TargetId = _huda.Id }, Ct);

        InboxItemView saraItem = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Layout", new InboxItemStanding(IsSettled: true)), (saraItem.Asked, saraItem.Standing));
        InboxItemView hudaItem = Assert.Single(await InboxOf(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Layout", new InboxItemStanding(due)), (hudaItem.Asked, hudaItem.Standing));

        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        InboxItemView hudaAfterCancel = Assert.Single(await InboxOf(_huda).GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(("Layout", new InboxItemStanding(IsSettled: true)), (hudaAfterCancel.Asked, hudaAfterCancel.Standing));
    }

    [Fact]
    public async Task Assignment_and_Intake_items_carry_their_own_dates_and_settle_when_no_longer_waiting()
    {
        DateOnly due = new(2026, 12, 18);
        await _mona.AssignAsync(_task, _sara.Id);
        await _sara.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, due), Ct);

        InboxItemView assigned = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal((null, new InboxItemStanding(due)), (assigned.Asked, assigned.Standing));

        await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        InboxItemView assignedDone = Assert.Single(await InboxOf(_sara).GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal(new InboxItemStanding(IsSettled: true), assignedDone.Standing);

        DateOnly requested = new(2026, 12, 24);
        long intakeTask = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Requests", _art), "Build endpoint");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = intakeTask, Date = requested }, Ct);
        await _mona.AssignTeamAsync(intakeTask, _engineering);

        InboxItemView landed = Assert.Single(await InboxOf(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal((null, new InboxItemStanding(requested, IsRequestedDate: true)), (landed.Asked, landed.Standing));

        await _engLead.AssignAsync(intakeTask, _omar.Id);
        InboxItemView landedSettled = Assert.Single(await InboxOf(_engLead).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal(new InboxItemStanding(IsSettled: true), landedSettled.Standing);
    }

    private IInboxService InboxOf(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
