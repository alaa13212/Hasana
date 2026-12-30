using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Reviews;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class InboxItemSettlingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly InboxItemStanding SETTLED = new(IsSettled: true);
    private static readonly DateOnly TODAY = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime);
    private static readonly DateOnly SOONER = TODAY.AddDays(1);
    private static readonly DateOnly LATER = TODAY.AddDays(2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _nadia = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _huda = null!;
    private long _product;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _product = await _workspace.CreateTeamAsync("Product");
        _art = await _workspace.CreateTeamAsync("Art", _product);
        _nadia = await _workspace.AddPersonToAsync("Nadia Mansour", (_product, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Reminders_to_a_lead_who_asked_their_own_team_wait_until_the_requests_are_routed()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await AskTeamAsync(lina);

        await RemindAfterAsync(1);
        (string?, InboxItemStanding) decisionDue = await StandingAsync(lina, NoticeKind.TeamDecisionDueSoon);
        (string?, InboxItemStanding) reviewDue = await StandingAsync(lina, NoticeKind.TeamReviewDueSoon);
        await RemindAfterAsync(6);

        Assert.Equal(("Flat or painted?", new InboxItemStanding(LATER)), decisionDue);
        Assert.Equal(("Layout", new InboxItemStanding(LATER)), reviewDue);
        Assert.Equal(("Flat or painted?", new InboxItemStanding(LATER)), await StandingAsync(lina, NoticeKind.TeamDecisionLate));
        Assert.Equal(("Layout", new InboxItemStanding(LATER)), await StandingAsync(lina, NoticeKind.TeamReviewLate));

        Assert.DoesNotContain(await ItemsAsync(lina), item => item.Kind is NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamReviewDueSoon);

        await RouteAsync(lina, _sara);

        Assert.Equal(("Flat or painted?", SETTLED), await StandingAsync(lina, NoticeKind.TeamDecisionLate));
        Assert.Equal(("Layout", SETTLED), await StandingAsync(lina, NoticeKind.TeamReviewLate));
    }

    [Fact]
    public async Task Word_to_the_Author_of_late_requests_names_the_one_still_waiting_due_first_and_in_the_end_the_first()
    {
        await AskAsync("Which font?", LATER);
        await AskAsync("Which colour?", SOONER);
        await RequestAsync(new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id], DueDate = LATER }, new DeliverableForm { Name = "Mockup", ReviewerIds = [_sara.Id], DueDate = SOONER });
        await RemindAfterAsync(7);
        Assert.Equal(("Which colour?", new InboxItemStanding(MoreCount: 1)), await StandingAsync(_mona, NoticeKind.DecisionLateForAuthor));
        Assert.Equal(("Mockup", new InboxItemStanding(MoreCount: 1)), await StandingAsync(_mona, NoticeKind.ReviewLateForAuthor));

        await DecideAsync("Which colour?", DecisionOutcome.Answered);
        await ApproveAsync(_sara, "Mockup");
        Assert.Equal(("Which font?", default(InboxItemStanding)), await StandingAsync(_mona, NoticeKind.DecisionLateForAuthor));
        Assert.Equal(("Copy", default(InboxItemStanding)), await StandingAsync(_mona, NoticeKind.ReviewLateForAuthor));

        await DecideAsync("Which font?", DecisionOutcome.Answered);
        await ApproveAsync(_sara, "Copy");
        Assert.Equal(("Which colour?", default(InboxItemStanding)), await StandingAsync(_mona, NoticeKind.DecisionLateForAuthor));
        Assert.Equal(("Mockup", default(InboxItemStanding)), await StandingAsync(_mona, NoticeKind.ReviewLateForAuthor));
    }

    [Fact]
    public async Task A_lead_above_told_while_the_team_had_no_lead_is_waited_for_until_its_Intake_item_is_triaged()
    {
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = LATER }, Ct);
        await _mona.AssignTeamAsync(_task, _art);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        await _workspace.Server.RunCheckAsync<TriageReminderWorker>();
        InboxItemStanding waiting = new(LATER, IsRequestedDate: true);
        Assert.Equal((null, waiting), await StandingAsync(_nadia, NoticeKind.TriageTargetPassed));

        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        Assert.Equal((null, waiting), await StandingAsync(_nadia, NoticeKind.TriageTargetPassed));

        await lina.AssignAsync(_task, _sara.Id);
        Assert.Equal((null, SETTLED), await StandingAsync(_nadia, NoticeKind.TriageTargetPassed));
    }

    [Fact]
    public async Task A_lead_above_told_while_the_team_had_no_lead_is_waited_for_until_its_requests_are_routed()
    {
        await AskTeamAsync(_mona);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        Assert.Equal(("Flat or painted?", new InboxItemStanding(LATER)), await StandingAsync(_nadia, NoticeKind.TeamDecisionRequested));
        Assert.Equal(("Layout", new InboxItemStanding(LATER)), await StandingAsync(_nadia, NoticeKind.TeamReviewRequested));

        await RouteAsync(lina, _sara);

        Assert.Equal(("Flat or painted?", SETTLED), await StandingAsync(_nadia, NoticeKind.TeamDecisionRequested));
        Assert.Equal(("Layout", SETTLED), await StandingAsync(_nadia, NoticeKind.TeamReviewRequested));
    }

    [Fact]
    public async Task A_lead_above_told_of_an_arrival_nobody_nearer_leads_is_waited_for_until_it_is_assigned()
    {
        await _mona.AssignTeamAsync(_task, _art);
        await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        Assert.False((await StandingAsync(_nadia, NoticeKind.LandedInIntake)).Standing.IsSettled);

        await _nadia.AcceptAsync(_task, _sara.Id);

        Assert.Equal((null, SETTLED), await StandingAsync(_nadia, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task A_lead_above_who_no_longer_leads_is_no_longer_waited_for_over_an_arrival()
    {
        await _mona.AssignTeamAsync(_task, _art);

        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _product, PersonId = _nadia.Id, Role = TeamRole.Member }, Ct);

        Assert.Equal((null, SETTLED), await StandingAsync(_nadia, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task Someone_who_no_longer_leads_the_team_is_no_longer_waited_for()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await AskTeamAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(waiting, _art);
        Assert.False((await StandingAsync(lina, NoticeKind.LandedInIntake)).Standing.IsSettled);

        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = lina.Id, Role = TeamRole.Member }, Ct);

        Assert.Equal((null, SETTLED), await StandingAsync(lina, NoticeKind.LandedInIntake));
        Assert.Equal(("Flat or painted?", SETTLED), await StandingAsync(lina, NoticeKind.TeamDecisionRequested));
        Assert.Equal(("Layout", SETTLED), await StandingAsync(lina, NoticeKind.TeamReviewRequested));
    }

    [Fact]
    public async Task Completing_the_task_settles_the_decisions_still_asked_on_it()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await AskAsync("Which font?", LATER);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Flat or painted?", TeamId = _art, AnswerBy = LATER }, Ct);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Equal(("Which font?", SETTLED), await StandingAsync(_sara, NoticeKind.DecisionRequested));
        Assert.Equal(("Flat or painted?", SETTLED), await StandingAsync(lina, NoticeKind.TeamDecisionRequested));
        Assert.Equal((false, false), (await IsNewAsync(_sara, NoticeKind.DecisionRequested), await IsNewAsync(lina, NoticeKind.TeamDecisionRequested)));
    }

    [Fact]
    public async Task An_approval_that_completes_the_task_settles_the_optional_reviews_still_asked_on_it()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await RequestAsync(
            new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id], DueDate = LATER },
            new DeliverableForm { Name = "Mockup", ReviewerIds = [_huda.Id], IsOptional = true, DueDate = LATER },
            new DeliverableForm { Name = "Layout", TeamId = _art, IsOptional = true, DueDate = LATER });

        await ApproveAsync(_sara, "Copy");

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.Tasks.AnyAsync(task => task.Id == _task && task.ClosedAt != null, Ct));
        Assert.Equal(("Mockup", SETTLED), await StandingAsync(_huda, NoticeKind.ReviewRequested));
        Assert.Equal(("Layout", SETTLED), await StandingAsync(lina, NoticeKind.TeamReviewRequested));
    }

    [Fact]
    public async Task Another_reviewers_answer_settles_the_item_when_any_one_of_them_is_enough()
    {
        await RequestAsync(new DeliverableForm { Name = "Layout", ReviewerIds = [_sara.Id, _huda.Id], Rule = ApprovalRule.AnyOne, DueDate = LATER });
        Assert.Equal(("Layout", new InboxItemStanding(LATER)), await StandingAsync(_huda, NoticeKind.ReviewRequested));

        await ApproveAsync(_sara, "Layout");

        Assert.Equal(("Layout", SETTLED), await StandingAsync(_huda, NoticeKind.ReviewRequested));
    }

    [Fact]
    public async Task Naming_another_decider_settles_the_item_of_the_one_asked_before()
    {
        await AskAsync("Which font?", LATER);
        DecisionRequestView request = await RequestOfAsync("Which font?");

        await _mona.DecisionRequests.ChangeAsync(new DecisionRequestForm { TaskId = _task, DecisionRequestId = request.Id, Question = "Which font?", DeciderId = _huda.Id, AnswerBy = LATER }, Ct);

        Assert.Equal(("Which font?", SETTLED), await StandingAsync(_sara, NoticeKind.DecisionRequested));
        Assert.Equal(("Which font?", new InboxItemStanding(LATER)), await StandingAsync(_huda, NoticeKind.DecisionRequested));
    }

    [Fact]
    public async Task A_declined_proposal_shows_its_question_and_settles_the_deciders_item()
    {
        await AskAsync("Drop the banner?", LATER);

        await DecideAsync("Drop the banner?", DecisionOutcome.Declined);

        Assert.Equal(("Drop the banner?", default(InboxItemStanding)), await StandingAsync(_mona, NoticeKind.ProposalDeclined));
        Assert.Equal(("Drop the banner?", SETTLED), await StandingAsync(_sara, NoticeKind.DecisionRequested));
    }

    [Fact]
    public async Task An_assignment_shows_no_Due_date_while_it_is_paused()
    {
        await _mona.AssignAsync(_task, _sara.Id);
        await _sara.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, LATER), Ct);
        Assert.Equal((null, new InboxItemStanding(LATER)), await StandingAsync(_sara, NoticeKind.Assigned));

        await _sara.RequestApprovalAsync(_task, _huda);

        Assert.Equal((null, default(InboxItemStanding)), await StandingAsync(_sara, NoticeKind.Assigned));
    }

    [Fact]
    public async Task A_later_round_of_a_Deliverable_waits_in_its_own_item_and_leaves_the_earlier_one_settled()
    {
        await RequestAsync(new DeliverableForm { Name = "Layout", ReviewerIds = [_sara.Id], DueDate = LATER });
        DeliverableView layout = await DeliverableOfAsync("Layout");
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = layout.Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Bigger" }, Ct);

        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = layout.Id }, Ct);

        List<InboxItemView> items = (await ItemsAsync(_sara)).Where(item => item.Kind == NoticeKind.ReviewRequested).OrderBy(item => item.Id).ToList();
        Assert.Equal(["Layout", "Layout"], items.Select(item => item.Asked));
        Assert.Equal([true, false], items.Select(item => item.Standing.IsSettled));
        Assert.NotNull(items[1].Standing.DueDate);
    }

    [Fact]
    public async Task Archived_and_snoozed_review_and_team_items_show_what_is_asked_and_settle()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await AskTeamAsync(_mona);
        long other = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = other, Deliverables = [new DeliverableForm { Name = "Ink", ReviewerIds = [_sara.Id], DueDate = LATER }] }, Ct);
        await PutAwayAsync(lina, (NoticeKind.TeamDecisionRequested, NoticeKind.TeamReviewRequested));
        await InboxOf(_sara).ArchiveAsync((await ItemsAsync(_sara)).Single(item => item.Kind == NoticeKind.ReviewRequested).Id);
        Assert.Equal(("Flat or painted?", new InboxItemStanding(LATER)), OnlyOf(await InboxOf(lina).GetArchivedAsync(Ct)));
        Assert.Equal(("Layout", new InboxItemStanding(LATER)), OnlyOf(await InboxOf(lina).GetSnoozedAsync(Ct)));
        Assert.Equal(("Ink", new InboxItemStanding(LATER)), OnlyOf(await InboxOf(_sara).GetArchivedAsync(Ct)));

        await RouteAsync(lina, _huda);
        await _mona.Reviews.CancelRequestAsync(other, Ct);

        Assert.Equal(("Flat or painted?", SETTLED), OnlyOf(await InboxOf(lina).GetArchivedAsync(Ct)));
        Assert.Equal(("Layout", SETTLED), OnlyOf(await InboxOf(lina).GetSnoozedAsync(Ct)));
        Assert.Equal(("Ink", SETTLED), OnlyOf(await InboxOf(_sara).GetArchivedAsync(Ct)));
    }

    [Fact]
    public async Task Another_lead_of_the_team_hears_live_when_a_request_is_routed_and_answered_and_is_no_longer_waited_for()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member other = await _workspace.AddPersonToAsync("Rami Saleh", (_art, TeamRole.Lead));
        await AskTeamAsync(_mona);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(other.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), signal.SignalAsync);

        await AssertHeardAsync(signal, async () => await lina.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = (await RequestOfAsync("Flat or painted?")).Id, TargetId = _sara.Id }, Ct));
        Assert.Equal(("Flat or painted?", SETTLED), await StandingAsync(other, NoticeKind.TeamDecisionRequested));
        await AssertHeardAsync(signal, async () => await lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await DeliverableOfAsync("Layout")).Id, TargetId = _sara.Id }, Ct));
        Assert.Equal(("Layout", SETTLED), await StandingAsync(other, NoticeKind.TeamReviewRequested));
        await AssertHeardAsync(signal, () => DecideAsync("Flat or painted?", DecisionOutcome.Answered));
        await AssertHeardAsync(signal, () => ApproveAsync(_sara, "Layout"));
    }

    [Fact]
    public async Task Requests_stop_being_new_for_everyone_told_once_routed_answered_cancelled_or_withdrawn()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member rami = await _workspace.AddPersonToAsync("Rami Saleh", (_art, TeamRole.Lead));
        await AskTeamAsync(_mona);
        Assert.Equal((true, true), (await IsNewAsync(rami, NoticeKind.TeamDecisionRequested), await IsNewAsync(rami, NoticeKind.TeamReviewRequested)));

        await RouteAsync(lina, _sara);
        Assert.Equal((false, false), (await IsNewAsync(rami, NoticeKind.TeamDecisionRequested), await IsNewAsync(rami, NoticeKind.TeamReviewRequested)));
        Assert.Equal((true, true), (await IsNewAsync(_sara, NoticeKind.DecisionRequested), await IsNewAsync(_sara, NoticeKind.ReviewRequested)));

        await DecideAsync("Flat or painted?", DecisionOutcome.Answered);
        Assert.Equal((false, true), (await IsNewAsync(_sara, NoticeKind.DecisionRequested), await IsNewAsync(_sara, NoticeKind.ReviewRequested)));

        await _sara.Reviews.HandAsync(new HandReviewForm { TaskId = _task, DeliverableId = (await DeliverableOfAsync("Layout")).Id, TargetId = _huda.Id }, Ct);
        Assert.Equal((false, true), (await IsNewAsync(_sara, NoticeKind.ReviewRequested), await IsNewAsync(_huda, NoticeKind.ReviewRequested)));

        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.False(await IsNewAsync(_huda, NoticeKind.ReviewRequested));
    }

    [Fact]
    public async Task A_withdrawn_decision_stops_being_new()
    {
        await AskAsync("Which font?", LATER);

        await _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = (await RequestOfAsync("Which font?")).Id }, Ct);

        Assert.False(await IsNewAsync(_sara, NoticeKind.DecisionRequested));
    }

    [Fact]
    public async Task An_arrival_triaged_by_another_and_a_task_with_somebody_else_stop_being_new_but_word_of_a_task_taken_away_or_closed_by_another_stays_new()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member rami = await _workspace.AddPersonToAsync("Rami Saleh", (_art, TeamRole.Lead));
        await _mona.AssignTeamAsync(_task, _art);
        Assert.True(await IsNewAsync(rami, NoticeKind.LandedInIntake));

        await lina.AcceptAsync(_task, _sara.Id);
        Assert.Equal((false, true), (await IsNewAsync(rami, NoticeKind.LandedInIntake), await IsNewAsync(_sara, NoticeKind.Assigned)));

        await lina.AssignAsync(_task, _huda.Id);
        Assert.Equal((false, true, true), (await IsNewAsync(_sara, NoticeKind.Assigned), await IsNewAsync(_sara, NoticeKind.TaskGivenAway), await IsNewAsync(_huda, NoticeKind.Assigned)));

        await lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        Assert.True(await IsNewAsync(_huda, NoticeKind.Assigned));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_task_its_assignee_completes_or_passes_on_stops_being_new_for_them(bool isCompleted)
    {
        await _mona.AssignAsync(_task, _sara.Id);
        Assert.True(await IsNewAsync(_sara, NoticeKind.Assigned));

        await (isCompleted ? _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct) : _sara.AssignAsync(_task, _huda.Id));

        Assert.False(await IsNewAsync(_sara, NoticeKind.Assigned));
    }

    [Fact]
    public async Task An_arrival_forwarded_to_a_team_below_is_dealt_with_for_every_lead_of_the_first_team_and_waits_for_the_other()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member rami = await _workspace.AddPersonToAsync("Rami Saleh", (_art, TeamRole.Lead));
        long ink = await _workspace.CreateTeamAsync("Ink", _art);
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Aziz", (ink, TeamRole.Lead));
        await _mona.AssignTeamAsync(_task, _art);

        await _workspace.Server.Api<IIntakeService>(lina.Browser).ForwardAsync(new SendToTeamForm { TaskId = _task, TeamId = ink }, Ct);

        Assert.Equal((null, SETTLED), await StandingAsync(rami, NoticeKind.LandedInIntake));
        Assert.False(await IsNewAsync(rami, NoticeKind.LandedInIntake));
        Assert.True(await IsNewAsync(dana, NoticeKind.LandedInIntake));
    }

    [Theory]
    [InlineData(Meanwhile.Snoozed)]
    [InlineData(Meanwhile.Archived)]
    [InlineData(Meanwhile.ToldAnew)]
    public async Task An_item_put_away_or_told_anew_while_a_change_settles_it_stays_new(Meanwhile meanwhile)
    {
        await AskAsync("Which font?", LATER);
        long request = (await RequestOfAsync("Which font?")).Id;
        long item = (await ItemsAsync(_sara)).Single(told => told.Kind == NoticeKind.DecisionRequested).Id;
        DateTimeOffset now = _workspace.Server.Clock.GetUtcNow();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction rival = await db.Database.BeginTransactionAsync(Ct);
        InboxItem held = await db.InboxItems.SingleAsync(told => told.Id == item, Ct);
        switch (meanwhile)
        {
            case Meanwhile.Snoozed:
                held.Snooze(now, SnoozePeriod.OneDay);
                break;
            case Meanwhile.Archived:
                held.Archive(now);
                break;
            case Meanwhile.ToldAnew:
                held.Renew(now.AddMinutes(1));
                break;
        }

        await db.SaveChangesAsync(Ct);

        Task withdrawal = _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = request }, Ct);
        await _workspace.Server.WaitForBlockedByAsync(db);
        await rival.CommitAsync(Ct);
        await withdrawal;

        Assert.True(await db.InboxItems.AsNoTracking().Where(told => told.Id == item).Select(told => told.SeenAt == null).SingleAsync(Ct));
    }

    [Fact]
    public async Task Settling_the_items_of_more_recipients_sends_no_more_queries()
    {
        QueryCount queries = new();
        _workspace.Server.Intercept(queries);
        await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await _workspace.AddPersonToAsync("Rami Saleh", (_art, TeamRole.Lead));
        await AskTeamAsync(_mona);
        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        int ofTwo = await queries.OfAsync(() => WithdrawAsync("Flat or painted?"));
        TestWorkspace.Member[] others = [await _workspace.AddPersonToAsync("Dana Aziz", (_art, TeamRole.Lead)), await _workspace.AddPersonToAsync("Omar Salem", (_art, TeamRole.Lead)), await _workspace.AddPersonToAsync("Hadi Karam", (_art, TeamRole.Lead))];
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Ink or paint?", TeamId = _art, AnswerBy = LATER }, Ct);

        int ofFive = await queries.OfAsync(() => WithdrawAsync("Ink or paint?"));

        Assert.False(await IsNewAsync(others[^1], NoticeKind.TeamDecisionRequested));
        Assert.Equal(ofTwo, ofFive);

        async Task WithdrawAsync(string question) =>
            await _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = (await RequestOfAsync(question)).Id }, Ct);
    }

    [Fact]
    public async Task An_open_Inbox_hears_live_that_an_item_is_dealt_with()
    {
        await RequestAsync(new DeliverableForm { Name = "Layout", ReviewerIds = [_sara.Id], DueDate = LATER });
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _sara.Id), signal.SignalAsync);

        await AssertHeardAsync(signal, () => _mona.Reviews.CancelRequestAsync(_task, Ct));
    }

    private static async Task AssertHeardAsync(ChangeSignal signal, Func<Task> change)
    {
        await signal.DrainAsync();
        await change();
        await signal.WaitAsync();
    }

    private static (string? Asked, InboxItemStanding Standing) OnlyOf(IReadOnlyList<InboxItemView> items)
    {
        InboxItemView item = Assert.Single(items);
        return (item.Asked, item.Standing);
    }

    private async Task PutAwayAsync(TestWorkspace.Member member, (NoticeKind Archived, NoticeKind Snoozed) kinds)
    {
        IReadOnlyList<InboxItemView> items = await ItemsAsync(member);
        await InboxOf(member).ArchiveAsync(items.Single(item => item.Kind == kinds.Archived).Id);
        await InboxOf(member).SnoozeAsync(new InboxRowPick(items.Single(item => item.Kind == kinds.Snoozed).Id, IsGroup: false), SnoozePeriod.OneDay);
    }

    private async Task RemindAfterAsync(int days)
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(days));
        await _workspace.Server.RunCheckAsync<ReviewReminderWorker>();
    }

    private Task AskAsync(string question, DateOnly answerBy) =>
        _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = question, DeciderId = _sara.Id, AnswerBy = answerBy }, Ct);

    private Task RequestAsync(params DeliverableForm[] deliverables) =>
        _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [.. deliverables] }, Ct);

    /// <summary>Has <paramref name="author" /> ask the team Art a decision and a review of the task, both due on <see cref="LATER" />.</summary>
    private async Task AskTeamAsync(TestWorkspace.Member author)
    {
        await author.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Flat or painted?", TeamId = _art, AnswerBy = LATER }, Ct);
        await author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Name = "Layout", TeamId = _art, DueDate = LATER }] }, Ct);
    }

    /// <summary>Has <paramref name="lead" /> route both requests <see cref="AskTeamAsync" /> makes to <paramref name="target" />.</summary>
    private async Task RouteAsync(TestWorkspace.Member lead, TestWorkspace.Member target)
    {
        await lead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = _task, DecisionRequestId = (await RequestOfAsync("Flat or painted?")).Id, TargetId = target.Id }, Ct);
        await lead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await DeliverableOfAsync("Layout")).Id, TargetId = target.Id }, Ct);
    }

    private async Task DecideAsync(string question, DecisionOutcome outcome)
    {
        DecisionRequestView request = await RequestOfAsync(question);
        await _sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = request.Id, Version = request.Version, Outcome = outcome, Answer = "Because." }, Ct);
    }

    private async Task ApproveAsync(TestWorkspace.Member reviewer, string deliverable) =>
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = (await DeliverableOfAsync(deliverable)).Id, Round = 1, Verdict = Verdict.Approve }, Ct);

    private async Task<DecisionRequestView> RequestOfAsync(string question) =>
        (await _mona.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!.Single(request => request.Rounds[^1].Question == question);

    private async Task<DeliverableView> DeliverableOfAsync(string name) =>
        (await _mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == name);

    /// <summary>Whether the only listed item of <paramref name="kind" /> is still new for <paramref name="member" />.</summary>
    private async Task<bool> IsNewAsync(TestWorkspace.Member member, NoticeKind kind) => Assert.Single(await ItemsAsync(member), item => item.Kind == kind).IsNew;

    /// <summary>What the only listed item of <paramref name="kind" /> asks of <paramref name="member" /> and where it stands.</summary>
    private async Task<(string? Asked, InboxItemStanding Standing)> StandingAsync(TestWorkspace.Member member, NoticeKind kind) =>
        OnlyOf((await ItemsAsync(member)).Where(item => item.Kind == kind).ToList());

    private async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member)
    {
        List<InboxItemView> items = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            items.AddRange(await InboxOf(member).GetItemsAsync(queue, Ct));

        return items;
    }

    private IInboxService InboxOf(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    /// <summary>What happens to an Inbox item while a change settles it.</summary>
    public enum Meanwhile
    {
        Snoozed,
        Archived,
        ToldAnew,
    }
}
