using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;
using ActivityKind = Hasana.Domain.Activity.ActivityKind;

namespace Hasana.Server.Apis.Tests;

public sealed class DueDatePauseTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _lead.AssignAsync(_task, _mona.Id);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_Due_date_stands_still_while_reviewers_hold_the_task_and_moves_out_by_the_paused_working_days_when_sent_back()
    {
        await DueOnAsync(10);
        await RequestAsync(_sara);
        GoTo(13);

        TaskDetail paused = await DetailAsync();
        Assert.Equal((false, 0, 3), (paused.IsLate, paused.Pause!.LateDays, paused.Pause.WaitedDays));
        Assert.Equal(["Sara Nasser"], paused.Pause.People.Select(person => person.Name));
        TaskRow row = await RowAsync();
        Assert.Equal((false, true), (row.IsLate, row.IsPaused));

        await VerdictAsync(_sara, Verdict.RequestChanges);

        TaskDetail resumed = await DetailAsync();
        Assert.Null(resumed.Pause);
        Assert.Equal((Day(15), Day(15), 0), (resumed.DueDate, resumed.OriginalDueDate, resumed.ManualPushCount));
        ActivityView moved = Assert.Single(await FeedAsync(), entry => entry.Kind == ActivityKind.DueDateExtended);
        Assert.Equal(("2026-12-10", "2026-12-15"), (moved.From, moved.To));
        Assert.Equal([(HasanaServer.START, At(13))], await PausesAsync());
    }

    [Fact]
    public async Task An_answer_moves_the_dates_at_least_one_working_day_and_a_cancelled_request_only_by_whole_days()
    {
        await DueOnAsync(10);
        await RequestAsync(_sara);
        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await ResubmitAsync();
        await VerdictAsync(_sara, Verdict.RequestChanges);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
        Assert.Equal(2, (await PausesAsync()).Count);
    }

    [Fact]
    public async Task Work_submitted_after_its_Due_date_keeps_the_late_days_it_had()
    {
        await DueOnAsync(9);
        GoTo(13);
        await RequestAsync(_sara);
        GoTo(15);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((false, 2, 2), (detail.IsLate, detail.Pause!.LateDays, detail.Pause.WaitedDays));
    }

    [Fact]
    public async Task An_approval_that_closes_the_task_moves_nothing_and_one_that_leaves_it_open_moves_the_dates()
    {
        await DueOnAsync(10);
        await RequestAsync(_sara);
        GoTo(13);
        await VerdictAsync(_sara, Verdict.Approve);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false }, Ct);
        _task = await _mona.QuickAddAsync(_project, "Stays open");
        await _lead.AssignAsync(_task, _mona.Id);
        await DueOnAsync(15);
        await RequestAsync(_sara);
        await VerdictAsync(_sara, Verdict.Approve);
        Assert.Equal(Day(16), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Only_the_paused_days_after_a_change_by_hand_count()
    {
        await DueOnAsync(10);
        await RequestAsync(_sara);
        GoTo(14);
        await DueOnAsync(17);
        GoTo(15);
        await VerdictAsync(_sara, Verdict.RequestChanges);

        Assert.Equal(Day(20), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_change_by_hand_that_was_undone_leaves_the_paused_days_counting_as_before()
    {
        await DueOnAsync(10);
        await RequestAsync(_sara);
        GoTo(14);
        DateChangeResult changed = await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(17)), Ct);
        await _mona.Dates.UndoDateChangeAsync(changed.UndoToken!.Value, Ct);
        GoTo(15);
        await VerdictAsync(_sara, Verdict.RequestChanges);

        Assert.Equal(Day(17), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_deliverable_back_with_the_assignee_runs_the_Due_date_and_an_optional_one_never_affects_it()
    {
        await DueOnAsync(10);
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_huda.Id] },
            new DeliverableForm { Name = "Poster", ReviewerIds = [_huda.Id], IsOptional = true });
        Assert.NotNull((await DetailAsync()).Pause);

        await VerdictAsync(_huda, (Verdict.RequestChanges, "Poster"));
        Assert.NotNull((await DetailAsync()).Pause);

        await VerdictAsync(_sara, (Verdict.RequestChanges, "Code"));
        Assert.Null((await DetailAsync()).Pause);
    }

    [Fact]
    public async Task The_Due_date_runs_while_every_reviewer_declined_until_someone_is_named_and_cancelling_stops_the_pause()
    {
        await RequestAsync(_sara);
        await _sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, Comment = "Away" }, Ct);
        Assert.Null((await DetailAsync()).Pause);

        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [_huda.Id] }],
        }, Ct);
        Assert.NotNull((await DetailAsync()).Pause);

        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Null((await DetailAsync()).Pause);
        Assert.Equal(2, (await PausesAsync()).Count);
    }

    [Fact]
    public async Task Taking_the_waited_deliverable_out_of_the_request_moves_only_by_whole_days()
    {
        await DueOnAsync(10);
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_huda.Id] });
        await VerdictAsync(_sara, (Verdict.Approve, "Code"));
        DeliverableView code = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");

        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = code.Id, Name = "Code", ReviewerIds = [_sara.Id] }],
        }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Null(detail.Pause);
        Assert.Equal(Day(10), detail.DueDate);
    }

    [Fact]
    public async Task Verdicts_given_at_the_same_time_end_the_pause_once()
    {
        await DueOnAsync(10);
        await RequestAsync(new DeliverableForm { ReviewerIds = [_sara.Id, _huda.Id] });
        long deliverable = (await OnlyAsync()).Id;

        await Task.WhenAll(new[] { _sara, _huda }.Select(reviewer => reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Redo" }, Ct)));

        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
        Assert.NotNull(Assert.Single(await PausesAsync()).Item2);
    }

    [Fact]
    public async Task A_team_newly_asked_is_reminded_of_a_date_another_team_was_reminded_of()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        long print = await _workspace.CreateTeamAsync("Print");
        TestWorkspace.Member printLead = await _workspace.AddPersonToAsync("Nadia Omar", (print, TeamRole.Lead));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(14);
        await RemindAsync();
        await AssertToldAsync(designLead, (InboxQueue.TeamIntake, NoticeKind.TeamReviewLate));

        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, TeamId = print }],
        }, Ct);

        await RemindAsync();
        await AssertToldAsync(printLead, (InboxQueue.TeamIntake, NoticeKind.TeamReviewLate));
    }

    [Fact]
    public async Task A_Decision_request_pauses_until_answered_or_withdrawn()
    {
        await DueOnAsync(10);
        await AskAsync();
        TaskDetail paused = await DetailAsync();
        Assert.Equal(["Sara Nasser"], paused.Pause!.People.Select(person => person.Name));

        await Decisions(_mona).WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = paused.DecisionRequests![0].Id }, Ct);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await AskAsync();
        DecisionRequestView asked = (await DetailAsync()).DecisionRequests!.Single(decision => decision.IsWaiting);
        await Decisions(_sara).DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = asked.Id, Version = asked.Version, Outcome = DecisionOutcome.Answered, Answer = "Blue" }, Ct);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Passing_the_Requested_date_tells_the_Requester_and_the_lead()
    {
        long task = await _huda.QuickAddAsync(await _huda.CreateProjectAsync("Asks", _art), "Asked for");
        await _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Day(10) }, Ct);
        await _huda.AssignTeamAsync(task, _art);
        await _lead.AssignAsync(task, _mona.Id);
        _task = task;
        await RequestAsync(_sara);
        await VerdictAsync(_sara, Verdict.RequestChanges);

        foreach (TestWorkspace.Member told in new[] { _huda, _lead })
        {
            InboxItemView notice = Assert.Single(await ItemsAsync(told, told == _huda ? InboxQueue.WaitingOnOthers : InboxQueue.Activity), item => item.Kind == NoticeKind.DueDateExtendedPastRequested && item.TaskId == task);
            Assert.DoesNotContain("Sara", notice.Text);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_Requester_and_the_lead_are_told_of_an_automatic_move_even_when_they_end_the_pause(bool isLead)
    {
        TestWorkspace.Member ender = isLead ? _lead : _huda;
        long task = await _huda.QuickAddAsync(await _huda.CreateProjectAsync("Asks", _art), "Asked for");
        await _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Day(10) }, Ct);
        await _huda.AssignTeamAsync(task, _art);
        await _lead.AssignAsync(task, _mona.Id);
        _task = task;
        await RequestAsync(ender);
        await VerdictAsync(ender, Verdict.RequestChanges);

        Assert.Single(await ItemsAsync(ender, isLead ? InboxQueue.Activity : InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.DueDateExtendedPastRequested);
    }

    [Theory]
    [InlineData(9, 17, 2)]
    [InlineData(17, 9, 0)]
    public async Task The_late_days_stay_as_they_were_when_the_Due_date_is_changed_during_the_pause(int due, int changed, int late)
    {
        await DueOnAsync(due);
        GoTo(13);
        await RequestAsync(_sara);
        await DueOnAsync(changed);

        Assert.Equal(late, (await DetailAsync()).Pause!.LateDays);
    }

    [Fact]
    public async Task A_later_round_after_routing_and_an_extension_counts_from_when_the_date_started_over()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        TestWorkspace.Member designer = await _workspace.AddPersonToAsync("Nadia Omar", (design, TeamRole.Member));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(15);
        await designLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, TargetId = designer.Id }, Ct);
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [designer.Id], DueDate = Day(20) }],
        }, Ct);
        await VerdictAsync(designer, Verdict.RequestChanges);
        await ResubmitAsync();

        Assert.Equal(Day(20), (await OnlyAsync()).DueDate);
    }

    [Fact]
    public async Task A_later_round_gets_at_least_one_working_day_when_the_earlier_date_was_today()
    {
        await RequestAsync(new DeliverableForm { ReviewerIds = [_sara.Id], DueDate = Day(8) });
        await VerdictAsync(_sara, Verdict.RequestChanges);
        await ResubmitAsync();

        Assert.Equal(Day(9), (await OnlyAsync()).DueDate);
    }

    [Fact]
    public async Task An_approved_deliverable_that_waits_again_for_a_changed_file_starts_its_Review_due_date_over()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_sara.Id] }, new DeliverableForm { Name = "Video", ReviewerIds = [_huda.Id] });
        await VerdictAsync(_sara, (Verdict.Approve, "Code"));
        GoTo(14);
        DeliverableView code = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");
        await _workspace.Server.Api<IAttachmentService>(_mona.Browser).AddLinkAsync(
            new NewLinkForm { Place = new AttachmentPlace { TaskId = _task, DeliverableId = code.Id, Round = 1 }, Url = "https://files.example/draft" }, Ct);

        DeliverableView waiting = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");
        Assert.Equal((Day(16), false), (waiting.DueDate, waiting.IsLate));
    }

    [Fact]
    public async Task A_person_gets_one_reminder_of_a_kind_for_a_task_however_many_deliverables_are_due()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_sara.Id] }, new DeliverableForm { Name = "Video", ReviewerIds = [_sara.Id] });
        GoTo(13);
        await RemindAsync();
        await AssertToldAsync(_sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewLate));
        await AssertToldAsync(_mona, (InboxQueue.Activity, NoticeKind.ReviewLateForAuthor));

        Assert.Single(await ItemsAsync(_sara, InboxQueue.ReviewsForMe), item => item.Kind == NoticeKind.ReviewLate);
        Assert.Single(await ItemsAsync(_mona, InboxQueue.Activity), item => item.Kind == NoticeKind.ReviewLateForAuthor);
    }

    [Fact]
    public async Task Each_deliverable_has_a_Review_due_date_which_a_later_round_gets_again()
    {
        await RequestAsync(_sara);
        Assert.Equal((Day(10), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));

        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [_sara.Id], DueDate = Day(13) }],
        }, Ct);
        GoTo(14);
        Assert.True((await OnlyAsync()).IsLate);

        await VerdictAsync(_sara, Verdict.RequestChanges);
        Assert.False((await OnlyAsync()).IsLate);

        await ResubmitAsync();
        Assert.Equal((Day(17), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));
    }

    [Fact]
    public async Task Routing_by_a_team_starts_the_Review_due_date_over_and_until_then_the_team_is_late()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        TestWorkspace.Member designer = await _workspace.AddPersonToAsync("Nadia Omar", (design, TeamRole.Member));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(14);
        Assert.True((await OnlyAsync()).IsLate);

        await designLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, TargetId = designer.Id }, Ct);

        Assert.Equal((Day(16), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));
    }

    [Fact]
    public async Task Rejected_work_is_reworked_or_closed_and_is_not_Done_until_a_new_round_is_approved()
    {
        long task = await _huda.QuickAddAsync(await _huda.CreateProjectAsync("Asks", _art), "Asked for");
        await _huda.AssignTeamAsync(task, _art);
        await _lead.AssignAsync(task, _mona.Id);
        _task = task;
        await RequestAsync(_sara);
        await VerdictAsync(_sara, Verdict.Reject);
        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        Assert.Single(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);

        await TestWorkspace.AssertRefusedAsync(Refusal.RejectedWorkNotCompleted, () => StatusAsync(WorkStatus.Done));
        await StatusAsync(WorkStatus.InProgress);
        await TestWorkspace.AssertRefusedAsync(Refusal.RejectedWorkNotCompleted, () => StatusAsync(WorkStatus.Done));
        Assert.Single(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);

        await StatusAsync(WorkStatus.Rejected);
        Assert.Single(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.ClosedAsRejected);
        foreach (WorkStatus reopened in new[] { WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done })
            await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(reopened));
    }

    [Fact]
    public async Task Resubmitting_beside_rejected_work_does_not_tell_the_Requester_again()
    {
        long task = await _huda.QuickAddAsync(await _huda.CreateProjectAsync("Asks", _art), "Asked for");
        await _huda.AssignTeamAsync(task, _art);
        await _lead.AssignAsync(task, _mona.Id);
        _task = task;
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_huda.Id] });
        await VerdictAsync(_sara, (Verdict.Reject, "Code"));
        await VerdictAsync(_huda, (Verdict.RequestChanges, "Video"));
        await StatusAsync(WorkStatus.InProgress);
        DeliverableView video = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Video");

        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = video.Id }, Ct);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        Assert.Single(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);
    }

    [Fact]
    public async Task A_Decision_request_past_its_date_is_late_and_a_later_round_gets_as_many_days()
    {
        await AskAsync(Day(13));
        GoTo(14);
        DecisionRequestView late = (await DetailAsync()).DecisionRequests![0];
        Assert.True(late.IsLate);

        await Decisions(_sara).DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = late.Id, Version = late.Version, Outcome = DecisionOutcome.RevisionAsked, Answer = "Which?" }, Ct);
        await Decisions(_mona).AskAsync(new DecisionRequestForm { TaskId = _task, DecisionRequestId = late.Id, Question = "Which colour?", DeciderId = _sara.Id }, Ct);

        Assert.Equal(Day(17), (await DetailAsync()).DecisionRequests![0].Rounds[^1].AnswerDue.Date);
    }

    [Fact]
    public async Task Reviewers_are_reminded_the_day_before_and_once_after_and_the_Author_once_after()
    {
        await RequestAsync(_sara);
        GoTo(9);
        await RemindAsync();
        await AssertToldAsync(_sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewDueSoon));

        GoTo(13);
        await RemindAsync();
        await AssertToldAsync(_sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewLate));
        await AssertToldAsync(_mona, (InboxQueue.Activity, NoticeKind.ReviewLateForAuthor));

        GoTo(14);
        await RemindAsync();
        IReadOnlyList<InboxItemView> items = await ItemsAsync(_sara, InboxQueue.ReviewsForMe);
        Assert.Single(items, item => item.Kind == NoticeKind.ReviewDueSoon);
        Assert.Single(items, item => item.Kind == NoticeKind.ReviewLate);
        Assert.Single(await ItemsAsync(_mona, InboxQueue.Activity), item => item.Kind == NoticeKind.ReviewLateForAuthor);
    }

    [Fact]
    public async Task A_decider_is_reminded_of_the_answer_by_date()
    {
        await AskAsync();
        GoTo(13);

        await RemindAsync();
        await AssertToldAsync(_sara, (InboxQueue.ReviewsForMe, NoticeKind.DecisionLate));
        await AssertToldAsync(_mona, (InboxQueue.Activity, NoticeKind.DecisionLateForAuthor));
    }

    /// <summary>The given day of December 2026; the tests start on Tuesday the 8th in a Sunday to Thursday work week.</summary>
    private static DateOnly Day(int day) => new(2026, 12, day);

    private static DateTimeOffset At(int day) => HasanaServer.START.AddDays(day - HasanaServer.START.Day);

    private void GoTo(int day) => _workspace.Server.Clock.Advance(At(day) - _workspace.Server.Clock.GetUtcNow());

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<TaskRow> RowAsync() =>
        (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == _task);

    private async Task<DeliverableView> OnlyAsync() => Assert.Single((await DetailAsync()).Review!.Deliverables);

    private IDecisionRequestService Decisions(TestWorkspace.Member member) => _workspace.Server.Api<IDecisionRequestService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> FeedAsync() => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) => _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private async Task<List<(DateTimeOffset, DateTimeOffset?)>> PausesAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        List<DueDatePause> pauses = await db.DueDatePauses.Where(pause => pause.TaskId == _task).OrderBy(pause => pause.Id).ToListAsync(Ct);
        return pauses.Select(pause => (pause.PausedAt, pause.ResumedAt)).ToList();
    }

    private Task DueOnAsync(int day) => _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(day)), Ct);

    private Task StatusAsync(WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private Task RequestAsync(TestWorkspace.Member reviewer) => RequestAsync(new DeliverableForm { ReviewerIds = [reviewer.Id] });

    private Task RequestAsync(params DeliverableForm[] deliverables) =>
        _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);

    private Task AskAsync(DateOnly? answerBy = null) =>
        Decisions(_mona).AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which colour?", DeciderId = _sara.Id, AnswerBy = answerBy }, Ct);

    private async Task ResubmitAsync() =>
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id }, Ct);

    private Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict) => VerdictAsync(reviewer, (verdict, string.Empty));

    private async Task VerdictAsync(TestWorkspace.Member reviewer, (Verdict Verdict, string Deliverable) answer)
    {
        (Verdict verdict, string name) = answer;
        DeliverableView deliverable = (await DetailAsync()).Review!.Deliverables.Single(item => item.Name == name);
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = _task,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = verdict,
            Comment = verdict == Verdict.Approve ? string.Empty : "Redo the sky",
        }, Ct);
    }

    private Task RemindAsync() => _workspace.Server.RunCheckAsync<ReviewReminderWorker>();

    private async Task AssertToldAsync(TestWorkspace.Member member, (InboxQueue Queue, NoticeKind Kind) expected)
    {
        (InboxQueue queue, NoticeKind kind) = expected;
        Assert.Contains(await ItemsAsync(member, queue), item => item.Kind == kind && item.TaskId == _task);
    }
}
