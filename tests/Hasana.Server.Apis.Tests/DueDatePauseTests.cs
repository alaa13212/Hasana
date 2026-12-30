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
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ActivityKind = Hasana.Domain.Activity.ActivityKind;

namespace Hasana.Server.Apis.Tests;

public sealed class DueDatePauseTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtReviewersCast.StartAsync(postgres);
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Lina.AssignAsync(_task, _cast.Mona.Id);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_Due_date_stands_still_while_reviewers_hold_the_task_and_moves_out_by_the_paused_working_days_when_sent_back()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);

        TaskDetail paused = await DetailAsync();
        Assert.Equal((false, 0, 3), (paused.IsLate, paused.Pause!.LateDays, paused.Pause.WaitedDays));
        Assert.Equal(["Sara Nasser"], paused.Pause.People.Select(person => person.Name));
        TaskRow row = await RowAsync();
        Assert.Equal((false, true), (row.IsLate, row.IsPaused));

        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);

        TaskDetail resumed = await DetailAsync();
        Assert.Null(resumed.Pause);
        Assert.Equal((Day(15), Day(15), 0), (resumed.DueDate, resumed.OriginalDueDate, resumed.PushCount));
        ActivityView moved = Assert.Single(await FeedAsync(), entry => entry.Kind == ActivityKind.DueDateExtended);
        Assert.Equal(("2026-12-10", "2026-12-15"), (moved.From, moved.To));
        Assert.Equal([(HasanaServer.START, At(13))], await PausesAsync());
    }

    [Fact]
    public async Task An_answer_moves_the_dates_at_least_one_working_day_and_a_cancelled_request_only_by_whole_days()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        await _cast.Mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await ResubmitAsync();
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
        Assert.Equal(2, (await PausesAsync()).Count);
    }

    [Fact]
    public async Task Several_quick_answers_in_a_day_move_the_dates_one_working_day_and_the_next_day_moves_them_again()
    {
        await DueOnAsync(10);
        for (int asked = 0; asked < 3; asked++)
        {
            await AskAsync();
            await AnswerAsync();
        }

        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        TaskDetail detail = await DetailAsync();
        Assert.Equal((Day(13), Day(13), 0), (detail.DueDate, detail.OriginalDueDate, detail.PushCount));
        ActivityView moved = Assert.Single(await FeedAsync(), entry => entry.Kind == ActivityKind.DueDateExtended);
        Assert.Equal(("2026-12-10", "2026-12-13"), (moved.From, moved.To));

        GoTo(9);
        await ResubmitAsync();
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(14), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_longer_wait_counts_in_full_beside_quick_answers_on_the_days_it_began_and_ended()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);

        await ResubmitAsync();
        GoTo(13);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(16), (await DetailAsync()).DueDate);

        await ResubmitAsync();
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.Equal(Day(16), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_quick_answer_moves_the_date_when_only_a_person_moved_it_that_day()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        await _cast.Mona.Reviews.CancelRequestAsync(_task, Ct);
        await DueOnAsync(14);
        await AskAsync();
        await AnswerAsync();
        Assert.Equal(Day(15), (await DetailAsync()).DueDate);

        await DueOnAsync(20);
        await AskAsync();
        await AnswerAsync();
        Assert.Equal(Day(20), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_quick_answer_after_midnight_in_Riyadh_moves_the_date_though_the_day_in_UTC_is_the_same()
    {
        await DueOnAsync(10);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(11.5));
        await AskAsync();
        await AnswerAsync();
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);

        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await AskAsync();
        await AnswerAsync();
        Assert.Equal(Day(14), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Work_submitted_after_its_Due_date_keeps_the_late_days_it_had()
    {
        await DueOnAsync(9);
        GoTo(13);
        await RequestAsync(_cast.Sara);
        GoTo(15);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((false, 2, 2), (detail.IsLate, detail.Pause!.LateDays, detail.Pause.WaitedDays));
    }

    [Fact]
    public async Task An_approval_that_closes_the_task_moves_nothing_and_one_that_leaves_it_open_moves_the_dates()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(13);
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await _cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Stays open");
        await _cast.Lina.AssignAsync(_task, _cast.Mona.Id);
        await DueOnAsync(15);
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.Approve);
        Assert.Equal(Day(16), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Only_the_paused_days_after_a_change_by_hand_count()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(14);
        await DueOnAsync(17);
        GoTo(15);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);

        Assert.Equal(Day(20), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_change_by_hand_that_was_undone_leaves_the_paused_days_counting_as_before()
    {
        await DueOnAsync(10);
        await RequestAsync(_cast.Sara);
        GoTo(14);
        DateChangeResult changed = await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(17)), Ct);
        await _cast.Mona.Dates.UndoDateChangeAsync(changed.UndoToken!.Value, Ct);
        GoTo(15);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);

        Assert.Equal(Day(17), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task A_deliverable_back_with_the_assignee_runs_the_Due_date_and_an_optional_one_never_affects_it()
    {
        await DueOnAsync(10);
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Huda.Id] },
            new DeliverableForm { Name = "Poster", ReviewerIds = [_cast.Huda.Id], IsOptional = true });
        Assert.NotNull((await DetailAsync()).Pause);

        await VerdictAsync(_cast.Huda, (Verdict.RequestChanges, "Poster"));
        Assert.NotNull((await DetailAsync()).Pause);

        await VerdictAsync(_cast.Sara, (Verdict.RequestChanges, "Code"));
        Assert.Null((await DetailAsync()).Pause);
    }

    [Fact]
    public async Task The_Due_date_runs_while_every_reviewer_declined_until_someone_is_named_and_cancelling_stops_the_pause()
    {
        await RequestAsync(_cast.Sara);
        await _cast.Sara.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, Comment = "Away" }, Ct);
        Assert.Null((await DetailAsync()).Pause);

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [_cast.Huda.Id] }],
        }, Ct);
        Assert.NotNull((await DetailAsync()).Pause);

        await _cast.Mona.Reviews.CancelRequestAsync(_task, Ct);
        Assert.Null((await DetailAsync()).Pause);
        Assert.Equal(2, (await PausesAsync()).Count);
    }

    [Fact]
    public async Task Taking_the_waited_deliverable_out_of_the_request_moves_only_by_whole_days()
    {
        await DueOnAsync(10);
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Huda.Id] });
        await VerdictAsync(_cast.Sara, (Verdict.Approve, "Code"));
        DeliverableView code = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = code.Id, Name = "Code", ReviewerIds = [_cast.Sara.Id] }],
        }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Null(detail.Pause);
        Assert.Equal(Day(10), detail.DueDate);
    }

    [Fact]
    public async Task Verdicts_given_at_the_same_time_end_the_pause_once()
    {
        await DueOnAsync(10);
        await RequestAsync(new DeliverableForm { ReviewerIds = [_cast.Sara.Id, _cast.Huda.Id] });
        long deliverable = (await OnlyAsync()).Id;

        await Task.WhenAll(new[] { _cast.Sara, _cast.Huda }.Select(reviewer => reviewer.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Redo" }, Ct)));

        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
        Assert.NotNull(Assert.Single(await PausesAsync()).Item2);
    }

    [Fact]
    public async Task A_team_newly_asked_is_reminded_of_a_date_another_team_was_reminded_of()
    {
        long design = await _cast.Workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _cast.Workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        long print = await _cast.Workspace.CreateTeamAsync("Print");
        TestWorkspace.Member printLead = await _cast.Workspace.AddPersonToAsync("Nadia Omar", (print, TeamRole.Lead));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(14);
        await RemindAsync();
        await AssertToldAsync(designLead, (InboxQueue.TeamIntake, NoticeKind.TeamReviewLate));

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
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

        await Decisions(_cast.Mona).WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = paused.DecisionRequests![0].Id }, Ct);
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await AskAsync();
        await AnswerAsync();
        Assert.Equal(Day(13), (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Passing_the_Requested_date_tells_the_Requester_and_the_lead()
    {
        long task = await _cast.Huda.QuickAddAsync(await _cast.Huda.CreateProjectAsync("Asks", _cast.ArtId), "Asked for");
        await _cast.Huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Day(10) }, Ct);
        await _cast.Huda.AssignTeamAsync(task, _cast.ArtId);
        await _cast.Lina.AssignAsync(task, _cast.Mona.Id);
        _task = task;
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);

        foreach (TestWorkspace.Member told in new[] { _cast.Huda, _cast.Lina })
        {
            InboxItemView notice = Assert.Single(await ItemsAsync(told, told == _cast.Huda ? InboxQueue.WaitingOnOthers : InboxQueue.Activity), item => item.Kind == NoticeKind.DueDateExtendedPastRequested && item.TaskId == task);
            Assert.DoesNotContain("Sara", notice.Text);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_Requester_and_the_lead_are_told_of_an_automatic_move_even_when_they_end_the_pause(bool isLead)
    {
        TestWorkspace.Member ender = isLead ? _cast.Lina : _cast.Huda;
        long task = await _cast.Huda.QuickAddAsync(await _cast.Huda.CreateProjectAsync("Asks", _cast.ArtId), "Asked for");
        await _cast.Huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = Day(10) }, Ct);
        await _cast.Huda.AssignTeamAsync(task, _cast.ArtId);
        await _cast.Lina.AssignAsync(task, _cast.Mona.Id);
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
        await RequestAsync(_cast.Sara);
        await DueOnAsync(changed);

        Assert.Equal(late, (await DetailAsync()).Pause!.LateDays);
    }

    [Fact]
    public async Task A_later_round_after_routing_and_an_extension_counts_from_when_the_date_started_over()
    {
        long design = await _cast.Workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _cast.Workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        TestWorkspace.Member designer = await _cast.Workspace.AddPersonToAsync("Nadia Omar", (design, TeamRole.Member));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(15);
        await designLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, TargetId = designer.Id }, Ct);
        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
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
        await RequestAsync(new DeliverableForm { ReviewerIds = [_cast.Sara.Id], DueDate = Day(8) });
        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        await ResubmitAsync();

        Assert.Equal(Day(9), (await OnlyAsync()).DueDate);
    }

    [Fact]
    public async Task An_approved_deliverable_that_waits_again_for_a_changed_file_starts_its_Review_due_date_over()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] }, new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Huda.Id] });
        await VerdictAsync(_cast.Sara, (Verdict.Approve, "Code"));
        GoTo(14);
        DeliverableView code = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");
        await _cast.Workspace.Server.Api<IAttachmentService>(_cast.Mona.Browser).AddLinkAsync(
            new NewLinkForm { Place = new AttachmentPlace { TaskId = _task, DeliverableId = code.Id, Round = 1 }, Url = "https://files.example/draft" }, Ct);

        DeliverableView waiting = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Code");
        Assert.Equal((Day(16), false), (waiting.DueDate, waiting.IsLate));
    }

    [Fact]
    public async Task A_person_gets_one_reminder_of_a_kind_for_a_task_however_many_deliverables_are_due()
    {
        await RequestAsync(new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] }, new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Sara.Id] });
        GoTo(13);
        await RemindAsync();
        await AssertToldAsync(_cast.Sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewLate));
        await AssertToldAsync(_cast.Mona, (InboxQueue.Activity, NoticeKind.ReviewLateForAuthor));

        Assert.Single(await ItemsAsync(_cast.Sara, InboxQueue.ReviewsForMe), item => item.Kind == NoticeKind.ReviewLate);
        Assert.Single(await ItemsAsync(_cast.Mona, InboxQueue.Activity), item => item.Kind == NoticeKind.ReviewLateForAuthor);
    }

    [Fact]
    public async Task Each_deliverable_has_a_Review_due_date_which_a_later_round_gets_again()
    {
        await RequestAsync(_cast.Sara);
        Assert.Equal((Day(10), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));

        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [_cast.Sara.Id], DueDate = Day(13) }],
        }, Ct);
        GoTo(14);
        Assert.True((await OnlyAsync()).IsLate);

        await VerdictAsync(_cast.Sara, Verdict.RequestChanges);
        Assert.False((await OnlyAsync()).IsLate);

        await ResubmitAsync();
        Assert.Equal((Day(17), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));
    }

    [Fact]
    public async Task Routing_by_a_team_starts_the_Review_due_date_over_and_until_then_the_team_is_late()
    {
        long design = await _cast.Workspace.CreateTeamAsync("Design");
        TestWorkspace.Member designLead = await _cast.Workspace.AddPersonToAsync("Zayd Ali", (design, TeamRole.Lead));
        TestWorkspace.Member designer = await _cast.Workspace.AddPersonToAsync("Nadia Omar", (design, TeamRole.Member));
        await RequestAsync(new DeliverableForm { TeamId = design });
        GoTo(14);
        Assert.True((await OnlyAsync()).IsLate);

        await designLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, TargetId = designer.Id }, Ct);

        Assert.Equal((Day(16), false), ((await OnlyAsync()).DueDate, (await OnlyAsync()).IsLate));
    }

    [Fact]
    public async Task Rejected_work_is_reworked_or_closed_and_is_not_Done_until_a_new_round_is_approved()
    {
        long task = await _cast.Huda.QuickAddAsync(await _cast.Huda.CreateProjectAsync("Asks", _cast.ArtId), "Asked for");
        await _cast.Huda.AssignTeamAsync(task, _cast.ArtId);
        await _cast.Lina.AcceptAsync(task, _cast.Mona.Id);
        _task = task;
        await RequestAsync(_cast.Sara);
        await VerdictAsync(_cast.Sara, Verdict.Reject);
        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        Assert.Single(await ItemsAsync(_cast.Huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);

        await TestWorkspace.AssertRefusedAsync(Refusal.RejectedWorkNotCompleted, () => StatusAsync(WorkStatus.Done));
        await StatusAsync(WorkStatus.InProgress);
        await TestWorkspace.AssertRefusedAsync(Refusal.RejectedWorkNotCompleted, () => StatusAsync(WorkStatus.Done));
        Assert.Single(await ItemsAsync(_cast.Huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);

        await StatusAsync(WorkStatus.Rejected);
        Assert.Single(await ItemsAsync(_cast.Huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.ClosedAsRejected);
        foreach (WorkStatus reopened in new[] { WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done })
            await TestWorkspace.AssertRefusedAsync(Refusal.ClosedByReviewNotReopened, () => StatusAsync(reopened));
    }

    [Fact]
    public async Task Resubmitting_beside_rejected_work_does_not_tell_the_Requester_again()
    {
        long task = await _cast.Huda.QuickAddAsync(await _cast.Huda.CreateProjectAsync("Asks", _cast.ArtId), "Asked for");
        await _cast.Huda.AssignTeamAsync(task, _cast.ArtId);
        await _cast.Lina.AcceptAsync(task, _cast.Mona.Id);
        _task = task;
        await RequestAsync(
            new DeliverableForm { Name = "Code", ReviewerIds = [_cast.Sara.Id] },
            new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Huda.Id] });
        await VerdictAsync(_cast.Sara, (Verdict.Reject, "Code"));
        await VerdictAsync(_cast.Huda, (Verdict.RequestChanges, "Video"));
        await StatusAsync(WorkStatus.InProgress);
        DeliverableView video = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == "Video");

        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = video.Id }, Ct);

        Assert.Equal(WorkStatus.ReviewRejected, (await DetailAsync()).Status);
        Assert.Single(await ItemsAsync(_cast.Huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.WorkRejected);
    }

    [Fact]
    public async Task A_Decision_request_past_its_date_is_late_and_a_later_round_gets_as_many_days()
    {
        await AskAsync(Day(13));
        GoTo(14);
        DecisionRequestView late = (await DetailAsync()).DecisionRequests![0];
        Assert.True(late.IsLate);

        await Decisions(_cast.Sara).DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = late.Id, Version = late.Version, Outcome = DecisionOutcome.RevisionAsked, Answer = "Which?" }, Ct);
        await Decisions(_cast.Mona).AskAsync(new DecisionRequestForm { TaskId = _task, DecisionRequestId = late.Id, Question = "Which colour?", DeciderId = _cast.Sara.Id }, Ct);

        Assert.Equal(Day(17), (await DetailAsync()).DecisionRequests![0].Rounds[^1].AnswerDue.Date);
    }

    [Fact]
    public async Task Reviewers_are_reminded_the_day_before_and_once_after_and_the_Author_once_after()
    {
        await RequestAsync(_cast.Sara);
        GoTo(9);
        await RemindAsync();
        await AssertToldAsync(_cast.Sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewDueSoon));

        GoTo(13);
        await RemindAsync();
        await AssertToldAsync(_cast.Sara, (InboxQueue.ReviewsForMe, NoticeKind.ReviewLate));
        await AssertToldAsync(_cast.Mona, (InboxQueue.Activity, NoticeKind.ReviewLateForAuthor));

        GoTo(14);
        await RemindAsync();
        IReadOnlyList<InboxItemView> items = await ItemsAsync(_cast.Sara, InboxQueue.ReviewsForMe);
        Assert.DoesNotContain(items, item => item.Kind == NoticeKind.ReviewDueSoon);
        Assert.Single(items, item => item.Kind == NoticeKind.ReviewLate);
        Assert.Single(await ItemsAsync(_cast.Mona, InboxQueue.Activity), item => item.Kind == NoticeKind.ReviewLateForAuthor);
    }

    [Fact]
    public async Task A_decider_is_reminded_of_the_answer_by_date()
    {
        await AskAsync();
        GoTo(13);

        await RemindAsync();
        await AssertToldAsync(_cast.Sara, (InboxQueue.ReviewsForMe, NoticeKind.DecisionLate));
        await AssertToldAsync(_cast.Mona, (InboxQueue.Activity, NoticeKind.DecisionLateForAuthor));
    }

    [Fact]
    public async Task A_past_answer_by_date_is_refused_unless_the_request_had_it_already()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerDueInPast, () => AskAsync(Day(7)));
        await AskAsync(Day(8));
        GoTo(13);
        DecisionRequestForm change = new() { TaskId = _task, DecisionRequestId = (await DetailAsync()).DecisionRequests![0].Id, Question = "Which font?", DeciderId = _cast.Sara.Id, AnswerBy = Day(8) };

        await Decisions(_cast.Mona).ChangeAsync(change, Ct);
        change.AnswerBy = Day(9);
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerDueInPast, () => Decisions(_cast.Mona).ChangeAsync(change, Ct));

        DecisionRoundView round = (await DetailAsync()).DecisionRequests![0].Rounds[^1];
        Assert.Equal(("Which font?", Day(8)), (round.Question, round.AnswerDue.Date));
    }

    [Fact]
    public async Task A_past_Review_due_date_is_refused_unless_the_deliverable_had_it_already()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerDueInPast, () => RequestAsync(new DeliverableForm { ReviewerIds = [_cast.Sara.Id], DueDate = Day(7) }));
        await RequestAsync(new DeliverableForm { ReviewerIds = [_cast.Sara.Id], DueDate = Day(8) });
        GoTo(13);
        DeliverableForm kept = new() { Id = (await OnlyAsync()).Id, Name = "Code", ReviewerIds = [_cast.Huda.Id], DueDate = Day(8) };

        await ChangeAsync(kept);
        kept.DueDate = Day(9);
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerDueInPast, () => ChangeAsync(kept));
        kept.DueDate = Day(8);
        await TestWorkspace.AssertRefusedAsync(Refusal.AnswerDueInPast, () => ChangeAsync(kept, new DeliverableForm { Name = "Video", ReviewerIds = [_cast.Sara.Id], DueDate = Day(12) }));

        DeliverableView deliverable = await OnlyAsync();
        Assert.Equal((Day(8), "Huda Karim"), (deliverable.DueDate, Assert.Single(deliverable.Reviewers).Person.Name));

        Task ChangeAsync(params DeliverableForm[] deliverables) => _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);
    }

    /// <summary>The given day of December 2026; the tests start on Tuesday the 8th in a Sunday to Thursday work week.</summary>
    private static DateOnly Day(int day) => new(2026, 12, day);

    private static DateTimeOffset At(int day) => HasanaServer.START.AddDays(day - HasanaServer.START.Day);

    private void GoTo(int day) => _cast.Workspace.Server.Clock.Advance(At(day) - _cast.Workspace.Server.Clock.GetUtcNow());

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<TaskRow> RowAsync() =>
        (await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == _task);

    private async Task<DeliverableView> OnlyAsync() => Assert.Single((await DetailAsync()).Review!.Deliverables);

    private IDecisionRequestService Decisions(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IDecisionRequestService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> FeedAsync() => _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_task, Ct);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) => _cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private async Task<List<(DateTimeOffset, DateTimeOffset?)>> PausesAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        List<DueDatePause> pauses = await db.DueDatePauses.Where(pause => pause.TaskId == _task).OrderBy(pause => pause.Id).ToListAsync(Ct);
        return pauses.Select(pause => (pause.PausedAt, pause.ResumedAt)).ToList();
    }

    private Task DueOnAsync(int day) => _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(day)), Ct);

    private Task StatusAsync(WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = status }, Ct);

    private Task RequestAsync(TestWorkspace.Member reviewer) => RequestAsync(new DeliverableForm { ReviewerIds = [reviewer.Id] });

    private Task RequestAsync(params DeliverableForm[] deliverables) =>
        _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);

    private Task AskAsync(DateOnly? answerBy = null) =>
        Decisions(_cast.Mona).AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which colour?", DeciderId = _cast.Sara.Id, AnswerBy = answerBy }, Ct);

    private async Task AnswerAsync()
    {
        DecisionRequestView asked = (await DetailAsync()).DecisionRequests!.Single(decision => decision.IsWaiting);
        await Decisions(_cast.Sara).DecideAsync(new DecideForm { TaskId = _task, DecisionRequestId = asked.Id, Version = asked.Version, Outcome = DecisionOutcome.Answered, Answer = "Blue" }, Ct);
    }

    private async Task ResubmitAsync() =>
        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id }, Ct);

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

    private Task RemindAsync() => _cast.Workspace.Server.RunCheckAsync<ReviewReminderWorker>();

    private async Task AssertToldAsync(TestWorkspace.Member member, (InboxQueue Queue, NoticeKind Kind) expected)
    {
        (InboxQueue queue, NoticeKind kind) = expected;
        Assert.Contains(await ItemsAsync(member, queue), item => item.Kind == kind && item.TaskId == _task);
    }
}
