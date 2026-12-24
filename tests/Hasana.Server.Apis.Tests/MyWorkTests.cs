using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Teams;
using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class MyWorkTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _lead = null!;
    private long _art;
    private long _project;

    private DateOnly Today => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task My_Tasks_lists_my_open_tasks_as_my_move_and_those_completed_in_the_last_7_days()
    {
        long sketch = await _mona.QuickAddOwnAsync(_project, "Sketch");
        long old = await _mona.QuickAddOwnAsync(_project, "Old");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = old, Status = WorkStatus.Done }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(8));
        long fresh = await _mona.QuickAddOwnAsync(_project, "Fresh");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = fresh, Status = WorkStatus.Done }, Ct);
        await _sara.QuickAddOwnAsync(_project, "Not mine");

        MyTasks mine = await MineAsync(_mona);

        Assert.Equal([sketch], Ids(mine.YourMove));
        Assert.Empty(mine.WaitingOnOthers);
        Assert.Equal([fresh], Ids(mine.CompletedThisWeek));
    }

    [Fact]
    public async Task My_Tasks_names_the_project_each_task_opens_in()
    {
        long sketch = await _mona.QuickAddOwnAsync(_project, "Sketch");
        long trailer = await _mona.QuickAddOwnAsync(await _mona.CreateProjectAsync("Trailer", _art), "Cut");

        MyTasks mine = await MineAsync(_mona);

        Assert.Equal([(sketch, "Spring release"), (trailer, "Trailer")], mine.YourMove.Select(row => (row.Task.Id, row.ProjectName)).OrderBy(row => row.Id));
    }

    [Fact]
    public async Task A_task_under_review_waits_on_others_is_the_reviewers_move_and_returns_to_the_top_marked_when_a_verdict_arrives()
    {
        long reviewed = await _mona.QuickAddOwnAsync(_project, "Reviewed");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long newer = await _mona.QuickAddOwnAsync(_project, "Newer");
        await _huda.RequestApprovalAsync(reviewed, _sara);

        MyTasks waiting = await MineAsync(_mona);
        MyTaskRow owed = Assert.Single((await MineAsync(_sara)).YourMove);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = reviewed, DeliverableId = await _mona.FirstDeliverableIdAsync(reviewed), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);
        MyTasks back = await MineAsync(_mona);

        Assert.Equal([reviewed], Ids(waiting.WaitingOnOthers));
        Assert.Equal([newer], Ids(waiting.YourMove));
        Assert.Equal((reviewed, OwedKind.Review, false), (owed.Task.Id, Assert.Single(owed.Owed).Kind, owed.IsAssigned));
        Assert.Equal([reviewed, newer], Ids(back.YourMove));
        Assert.True(back.YourMove[0].IsBack);
        Assert.Empty((await MineAsync(_sara)).YourMove);
    }

    [Fact]
    public async Task A_cancelled_review_brings_no_back_mark_and_one_of_two_approvals_keeps_the_task_waiting()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await _huda.RequestApprovalAsync(task, _sara, _lead);
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await _mona.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));

        await _mona.Reviews.CancelRequestAsync(task, Ct);

        Assert.False(Assert.Single((await MineAsync(_mona)).YourMove).IsBack);
    }

    [Fact]
    public async Task A_Decision_request_waits_on_others_until_decided()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which?", DeciderId = _sara.Id }, Ct);

        MyTasks waiting = await MineAsync(_mona);
        MyTaskRow owed = Assert.Single((await MineAsync(_sara)).YourMove);
        DecisionRequestView request = Assert.Single((await _sara.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Flat" }, Ct);

        Assert.Equal([task], Ids(waiting.WaitingOnOthers));
        Assert.Equal(OwedKind.Decision, Assert.Single(owed.Owed).Kind);
        Assert.True(Assert.Single((await MineAsync(_mona)).YourMove).IsBack);
        Assert.Contains(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.DecisionMade);
    }

    [Fact]
    public async Task An_unanswered_Ask_requester_question_waits_on_others_until_the_Requester_answers()
    {
        long task = await _sara.QuickAddAsync(_project, "Poster");
        await _sara.AssignTeamAsync(task, _art);
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);
        await _lead.AssignAsync(task, _mona.Id);

        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));
        Assert.Contains(await ItemsAsync(_sara, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.QuestionAsked);

        await CommentAsync(_huda, (task, "I wonder too"));
        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));

        await CommentAsync(_sara, (task, "A2"));

        Assert.True(Assert.Single((await MineAsync(_mona)).YourMove).IsBack);
        Assert.Contains(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.QuestionAnswered);
        Assert.Contains(await ItemsAsync(_lead, InboxQueue.Activity), item => item.Kind == NoticeKind.QuestionAnswered);
    }

    [Fact]
    public async Task An_answer_that_mentions_the_assignees_team_tells_its_lead_once()
    {
        long task = await _sara.QuickAddAsync(_project, "Poster");
        await _sara.AssignTeamAsync(task, _art);
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);
        await _lead.AssignAsync(task, _lead.Id);

        await CommentAsync(_sara, (task, $"A2 [@Art](hasana:team/{_art})"));

        Assert.Equal([NoticeKind.MentionedYourTeam], (await ItemsAsync(_lead, InboxQueue.Activity)).Select(item => item.Kind).Where(kind => kind != NoticeKind.LandedInIntake));
        Assert.DoesNotContain(await ItemsAsync(_lead, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.QuestionAnswered);
    }

    [Fact]
    public async Task Verdicts_on_my_waiting_task_and_triage_of_my_request_land_in_Waiting_on_others_and_mentions_stay_in_Activity()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await _huda.RequestApprovalAsync(task, _sara);
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await _mona.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
        long asked = await _huda.QuickAddAsync(_project, "Poster");
        await _huda.AssignTeamAsync(asked, _art);
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).DeclineAsync(new DeclineForm { TaskId = asked, Reason = "No budget" }, Ct);
        await CommentAsync(_sara, (task, $"[@x](hasana:person/{_mona.Id})"));

        Assert.Equal([NoticeKind.ReviewApproved], (await ItemsAsync(_mona, InboxQueue.WaitingOnOthers)).Select(item => item.Kind));
        Assert.Equal([NoticeKind.Declined], (await ItemsAsync(_huda, InboxQueue.WaitingOnOthers)).Select(item => item.Kind));
        Assert.Equal([NoticeKind.MentionedYou], (await ItemsAsync(_mona, InboxQueue.Activity)).Select(item => item.Kind));
        InboxQueueSummary badge = (await _workspace.Server.Api<IInboxService>(_mona.Browser).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.WaitingOnOthers);
        Assert.Equal(1, badge.NewCount);
    }

    [Fact]
    public async Task Your_move_keeps_the_order_I_drag_it_into_and_newly_assigned_tasks_arrive_on_top()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "First");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await _mona.QuickAddOwnAsync(_project, "Second");
        Assert.Equal([second, first], Ids((await MineAsync(_mona)).YourMove));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await MoveAsync(_mona, (second, null));

        Assert.Equal([first, second], Ids((await MineAsync(_mona)).YourMove));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long third = await _mona.QuickAddOwnAsync(_project, "Third");
        Assert.Equal([third, first, second], Ids((await MineAsync(_mona)).YourMove));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await MoveAsync(_mona, (second, third));

        Assert.Equal([second, third, first], Ids((await MineAsync(_mona)).YourMove));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => MoveAsync(_sara, (first, null)));
    }

    [Fact]
    public async Task My_own_sections_hold_the_tasks_I_drag_into_them_in_order_and_removing_one_returns_its_tasks_to_Your_move()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "First");
        long second = await _mona.QuickAddOwnAsync(_project, "Second");
        long third = await _mona.QuickAddOwnAsync(_project, "Third");
        long later = await Work(_mona).AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);
        long someday = await Work(_mona).AddSectionAsync(new NewMyTaskSectionForm { Name = "Someday" }, Ct);

        await Work(_mona).MoveAsync(new MoveMyTaskForm { TaskId = first, SectionId = later }, Ct);
        await Work(_mona).MoveAsync(new MoveMyTaskForm { TaskId = second, SectionId = later, BeforeTaskId = first }, Ct);

        MyTasks mine = await MineAsync(_mona);
        Assert.Equal([third], Ids(mine.YourMove));
        Assert.Equal([("Later", new[] { second, first }), ("Someday", Array.Empty<long>())],
            mine.Sections!.Select(section => (section.Name, Ids(section.Tasks))));

        await Work(_mona).RenameSectionAsync(new RenameMyTaskSectionForm { SectionId = someday, Name = "Next month" }, Ct);
        await Work(_mona).RemoveSectionAsync(later, Ct);

        mine = await MineAsync(_mona);
        Assert.Equal(new[] { first, second, third }.Order(), Ids(mine.YourMove).Order());
        Assert.Equal(["Next month"], mine.Sections!.Select(section => section.Name));
        Assert.Empty((await MineAsync(_sara)).Sections ?? []);
    }

    [Fact]
    public async Task Nobody_moves_into_renames_or_removes_another_persons_section_and_a_section_needs_a_name()
    {
        long task = await _sara.QuickAddOwnAsync(_project, "Sketch");
        long monas = await Work(_mona).AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(_sara).MoveAsync(new MoveMyTaskForm { TaskId = task, SectionId = monas }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(_sara).RenameSectionAsync(new RenameMyTaskSectionForm { SectionId = monas, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(_sara).RemoveSectionAsync(monas, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName, () => Work(_mona).AddSectionAsync(new NewMyTaskSectionForm { Name = " " }, Ct));
        Assert.Equal(["Later"], (await MineAsync(_mona)).Sections!.Select(section => section.Name));
    }

    [Fact]
    public async Task Live_updates_tell_a_person_and_nobody_else_that_their_Inbox_changed()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_sara.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, _sara.Id), signal.SignalAsync);
        ChangeSignal other = new();
        await using IAsyncDisposable refused = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, _huda.Id), other.SignalAsync);

        await _huda.RequestApprovalAsync(task, _sara);

        await signal.WaitAsync();
        await other.AssertNoneAsync();
    }

    [Fact]
    public async Task The_Today_view_lists_my_late_and_due_tasks_the_answers_due_and_the_late_Intake_of_teams_I_lead_directly()
    {
        long late = await _lead.QuickAddOwnAsync(_project, "Late");
        long due = await _lead.QuickAddOwnAsync(_project, "Due");
        long later = await _lead.QuickAddOwnAsync(_project, "Later");
        long paused = await _lead.QuickAddOwnAsync(_project, "Paused");
        await _huda.RequestApprovalAsync(paused, _mona);
        long reviewed = await _mona.QuickAddOwnAsync(_project, "Reviewed");
        await _huda.RequestApprovalAsync(reviewed, _lead);
        long waiting = await _sara.QuickAddAsync(_project, "Waiting");
        await _sara.AssignTeamAsync(waiting, _art);
        long below = await _workspace.CreateTeamAsync("Comics", _art);
        long belowWaiting = await _sara.QuickAddAsync(_project, "Below");
        await _sara.AssignTeamAsync(belowWaiting, below);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));
        await SetDueAsync(late, Today.AddDays(-1));
        await _lead.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(late, Today.AddDays(-3)), Ct);
        await SetDueAsync(due, Today);
        await SetDueAsync(later, Today.AddDays(1));
        await SetDueAsync(paused, Today.AddDays(-1));

        TodayView today = await Work(_lead).GetTodayAsync(Ct);

        Assert.Equal([(late, Today.AddDays(-3), true), (due, null, false)], today.Tasks.Select(task => (task.TaskId, task.StartDate, task.IsLate)));
        Assert.Equal([(reviewed, OwedKind.Review, true)], today.Answers.Select(answer => (answer.OnTask.TaskId, answer.OnTask.Owed.Kind, answer.IsLate)));
        Assert.Equal([waiting], today.Intake.Select(item => item.TaskId));
        TodayView member = await Work(_huda).GetTodayAsync(Ct);
        Assert.Equal((0, 0, 0), (member.Tasks.Count, member.Answers.Count, member.Intake.Count));
    }

    [Fact]
    public async Task Moves_made_at_the_same_time_all_land()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "First");
        long second = await _mona.QuickAddOwnAsync(_project, "Second");
        long third = await _mona.QuickAddOwnAsync(_project, "Third");

        await Task.WhenAll(MoveAsync(_mona, (first, null)), MoveAsync(_mona, (second, null)), MoveAsync(_mona, (third, null)));

        Assert.Equal(new[] { first, second, third }.Order(), Ids((await MineAsync(_mona)).YourMove).Order());
    }

    [Fact]
    public async Task A_task_keeps_waiting_while_any_deliverable_sits_with_reviewers_and_comes_back_only_once_nothing_does()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = task,
            Deliverables =
            [
                new DeliverableForm { Name = "Art", ReviewerIds = [_sara.Id] },
                new DeliverableForm { Name = "Copy", ReviewerIds = [_lead.Id, _sara.Id], Rule = ApprovalRule.All },
            ],
        }, Ct);
        IReadOnlyList<long> deliverables = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Select(deliverable => deliverable.Id).ToList();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await GiveAsync(_sara, (task, deliverables[0], Verdict.RequestChanges));
        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));

        await GiveAsync(_lead, (task, deliverables[1], Verdict.Approve));
        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await GiveAsync(_sara, (task, deliverables[1], Verdict.RequestChanges));

        Assert.True(Assert.Single((await MineAsync(_mona)).YourMove).IsBack);
    }

    [Fact]
    public async Task A_team_review_and_a_team_decision_are_owed_by_its_lead_until_routed_and_by_no_member()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        TestWorkspace.Member writer = await _workspace.AddPersonToAsync("Omar Haddad", (copy, TeamRole.Member));
        TestWorkspace.Member copyLead = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Lead));
        long reviewed = await _mona.QuickAddOwnAsync(_project, "Reviewed");
        long decided = await _mona.QuickAddOwnAsync(_project, "Decided");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = reviewed, Deliverables = [new DeliverableForm { TeamId = copy }] }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which?", TeamId = copy }, Ct);

        MyTasks leads = await MineAsync(copyLead);
        Assert.Empty((await MineAsync(writer)).YourMove);
        Assert.Equal([OwedKind.Review, OwedKind.Decision], leads.YourMove.SelectMany(row => row.Owed).Select(owed => owed.Kind).Order());
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));
        Assert.Equal(2, (await Work(copyLead).GetTodayAsync(Ct)).Answers.Count);

        await copyLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = reviewed, DeliverableId = await _mona.FirstDeliverableIdAsync(reviewed), TargetId = writer.Id }, Ct);

        Assert.Equal([reviewed], Ids((await MineAsync(writer)).YourMove));
        Assert.Equal([decided], Ids((await MineAsync(copyLead)).YourMove));
    }

    [Fact]
    public async Task What_is_owed_on_a_task_is_told_by_kind_with_its_count_and_soonest_date_and_follows_each_answer()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await RequestTwoAsync(task, (Today.AddDays(9), Today.AddDays(5)));
        await AskAsync(task, Today.AddDays(7));
        await AskAsync(task, Today.AddDays(6));
        IReadOnlyList<long> deliverables = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Select(deliverable => deliverable.Id).ToList();
        OwedOfKind decisions = new(OwedKind.Decision, 2, Today.AddDays(6));

        Assert.Equal([new OwedOfKind(OwedKind.Review, 2, Today.AddDays(5)), decisions], await OwedAsync(_sara));

        ChangeSignal sara = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);
        await GiveAsync(_sara, (task, deliverables[1], Verdict.Approve));
        await sara.WaitAsync();
        Assert.Equal([decisions, new OwedOfKind(OwedKind.Review, 1, Today.AddDays(9))], await OwedAsync(_sara));

        await GiveAsync(_sara, (task, deliverables[0], Verdict.RequestChanges));
        await sara.WaitAsync();
        Assert.Equal([decisions], await OwedAsync(_sara));
    }

    [Fact]
    public async Task Answering_one_of_two_decisions_updates_the_count_and_tells_the_decider_live()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await AskAsync(task, Today.AddDays(6));
        await AskAsync(task, Today.AddDays(7));
        DecisionRequestView soonest = (await _sara.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.MinBy(request => request.Id)!;
        Assert.Equal([new OwedOfKind(OwedKind.Decision, 2, Today.AddDays(6))], await OwedAsync(_sara));
        ChangeSignal sara = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);

        await _sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = soonest.Id, Version = soonest.Version, Outcome = DecisionOutcome.Answered, Answer = "Flat" }, Ct);

        await sara.WaitAsync();
        Assert.Equal([new OwedOfKind(OwedKind.Decision, 1, Today.AddDays(7))], await OwedAsync(_sara));
    }

    [Fact]
    public async Task A_task_keeps_its_place_while_more_answers_due_no_sooner_come_to_be_owed_on_it()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "First");
        long second = await _mona.QuickAddOwnAsync(_project, "Second");
        await AskAsync(first, Today.AddDays(5));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await AskAsync(second, Today.AddDays(5));
        Assert.Equal([second, first], Ids((await MineAsync(_sara)).YourMove));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await RequestTwoAsync(first, (Today.AddDays(5), Today.AddDays(9)));
        await AskAsync(first, Today.AddDays(8));

        MyTasks mine = await MineAsync(_sara);
        Assert.Equal([second, first], Ids(mine.YourMove));
        Assert.Equal([2, 2], mine.YourMove[1].Owed.Select(owed => owed.Count));
    }

    [Fact]
    public async Task Today_counts_all_that_is_owed_of_a_kind_with_one_due_and_leaves_out_the_kind_with_none()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await RequestTwoAsync(task, (Today, Today.AddDays(9)));
        await AskAsync(task, Today.AddDays(3));

        TodayAnswer answer = Assert.Single((await Work(_sara).GetTodayAsync(Ct)).Answers);

        Assert.Equal((task, new OwedOfKind(OwedKind.Review, 2, Today), false), (answer.OnTask.TaskId, answer.OnTask.Owed, answer.IsLate));
    }

    [Fact]
    public async Task A_question_stops_waiting_once_the_task_is_assigned_to_its_Requester_and_stays_so_when_reassigned()
    {
        long task = await _sara.QuickAddAsync(_project, "Poster");
        await _sara.AssignTeamAsync(task, _art);
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);

        await _lead.AssignAsync(task, _sara.Id);
        Assert.Equal([task], Ids((await MineAsync(_sara)).YourMove));

        await _lead.AssignAsync(task, _mona.Id);
        Assert.Equal([task], Ids((await MineAsync(_mona)).YourMove));
    }

    [Fact]
    public async Task A_verdict_on_a_task_the_Requester_is_told_of_lands_in_their_Waiting_on_others()
    {
        long task = await _huda.QuickAddAsync(_project, "Poster");
        await _huda.AssignTeamAsync(task, _art);
        await _huda.RequestApprovalAsync(task, _sara);
        await GiveAsync(_sara, (task, await _mona.FirstDeliverableIdAsync(task), Verdict.Approve));

        Assert.Contains(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.ReviewApproved);
    }

    [Fact]
    public async Task Live_updates_tell_a_person_of_their_My_Tasks_when_they_take_a_task_reorder_or_come_to_owe_an_answer()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch");
        long other = await _mona.QuickAddOwnAsync(_project, "Other");
        ChangeSignal mona = new();
        ChangeSignal sara = new();
        await using IAsyncDisposable monaWatch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _mona.Id), mona.SignalAsync);
        await using IAsyncDisposable saraWatch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);

        await _mona.AssignAsync(task, _mona.Id);
        await mona.WaitAsync();
        await sara.AssertNoneAsync();

        await MoveAsync(_mona, (other, null));
        await mona.WaitAsync();

        await _huda.RequestApprovalAsync(task, _sara);
        await sara.WaitAsync();
    }

    [Fact]
    public async Task A_review_asked_while_the_assignee_reorders_leaves_no_back_mark()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        long other = await _mona.QuickAddOwnAsync(_project, "Other");
        await _huda.RequestApprovalAsync(task, _sara);
        await GiveAsync(_sara, (task, await _mona.FirstDeliverableIdAsync(task), Verdict.RequestChanges));
        Assert.True((await MineAsync(_mona)).YourMove.Single(row => row.Task.Id == task).IsBack);
        long deliverable = await _mona.FirstDeliverableIdAsync(task);

        await Task.WhenAll(MoveAsync(_mona, (other, null)), _huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = task, DeliverableId = deliverable }, Ct));

        Assert.False((await MineAsync(_mona)).WaitingOnOthers.Single().IsBack);
    }

    [Fact]
    public async Task Live_updates_tell_a_person_of_their_My_Tasks_when_an_answer_stops_or_starts_being_theirs()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Member));
        long task = await _mona.QuickAddOwnAsync(_project, "Decided");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which?", DeciderId = _sara.Id }, Ct);
        long request = (await _mona.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.Single().Id;
        ChangeSignal sara = new();
        ChangeSignal seated = new();
        await using IAsyncDisposable saraWatch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);
        await using IAsyncDisposable linaWatch = await _workspace.Server.ChangeFeed(lina.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, lina.Id), seated.SignalAsync);

        await _mona.DecisionRequests.ChangeAsync(new DecisionRequestForm { TaskId = task, DecisionRequestId = request, Question = "Which?", DeciderId = _huda.Id }, Ct);
        await sara.WaitAsync();

        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).SetMemberAsync(new MembershipForm { TeamId = copy, PersonId = lina.Id, Role = TeamRole.Lead }, Ct);
        await seated.WaitAsync();

        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(task, Ct);
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        await using IAsyncDisposable again = await _workspace.Server.ChangeFeed(_huda.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _huda.Id), sara.SignalAsync);
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(task, Ct);
        await sara.WaitAsync();
    }

    private static long[] Ids(IEnumerable<MyTaskRow> rows) => rows.Select(row => row.Task.Id).ToArray();

    private IMyWorkService Work(TestWorkspace.Member member) => _workspace.Server.Api<IMyWorkService>(member.Browser);

    private Task<MyTasks> MineAsync(TestWorkspace.Member member) => Work(member).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private Task MoveAsync(TestWorkspace.Member member, (long TaskId, long? Before) move) =>
        Work(member).MoveAsync(new MoveMyTaskForm { TaskId = move.TaskId, BeforeTaskId = move.Before }, Ct);

    private Task GiveAsync(TestWorkspace.Member reviewer, (long TaskId, long DeliverableId, Verdict Verdict) verdict) =>
        reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = verdict.TaskId, DeliverableId = verdict.DeliverableId, Round = 1, Verdict = verdict.Verdict, Comment = "Note" }, Ct);

    /// <summary>Asks Sara for a verdict on two deliverables of the task, due on the two dates.</summary>
    private Task RequestTwoAsync(long taskId, (DateOnly Art, DateOnly Copy) due) => _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm
    {
        TaskId = taskId,
        Deliverables =
        [
            new DeliverableForm { Name = "Art", ReviewerIds = [_sara.Id], DueDate = due.Art },
            new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id], DueDate = due.Copy },
        ],
    }, Ct);

    private Task AskAsync(long taskId, DateOnly answerBy) =>
        _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = taskId, Question = "Which?", DeciderId = _sara.Id, AnswerBy = answerBy }, Ct);

    /// <summary>What the member owes on the only task of their Your move.</summary>
    private async Task<IReadOnlyList<OwedOfKind>> OwedAsync(TestWorkspace.Member member) => Assert.Single((await MineAsync(member)).YourMove).Owed;

    private Task CommentAsync(TestWorkspace.Member author, (long TaskId, string Body) comment) =>
        _workspace.Server.Api<ICommentService>(author.Browser).AddCommentAsync(new NewCommentForm { TaskId = comment.TaskId, Body = comment.Body }, Ct);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }
}
