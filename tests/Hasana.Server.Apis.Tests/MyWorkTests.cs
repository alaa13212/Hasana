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
        long sketch = await TaskOfAsync(_mona, "Sketch");
        long old = await TaskOfAsync(_mona, "Old");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = old, Status = WorkStatus.Done }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(8));
        long fresh = await TaskOfAsync(_mona, "Fresh");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = fresh, Status = WorkStatus.Done }, Ct);
        await TaskOfAsync(_sara, "Not mine");

        MyTasks mine = await MineAsync(_mona);

        Assert.Equal([sketch], Ids(mine.YourMove));
        Assert.Empty(mine.WaitingOnOthers);
        Assert.Equal([fresh], Ids(mine.CompletedThisWeek));
    }

    [Fact]
    public async Task A_task_under_review_waits_on_others_is_the_reviewers_move_and_returns_to_the_top_marked_when_a_verdict_arrives()
    {
        long reviewed = await TaskOfAsync(_mona, "Reviewed");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long newer = await TaskOfAsync(_mona, "Newer");
        await RequestAsync(reviewed, _sara);

        MyTasks waiting = await MineAsync(_mona);
        MyTaskRow owed = Assert.Single((await MineAsync(_sara)).YourMove);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = reviewed, DeliverableId = await DeliverableOfAsync(reviewed), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);
        MyTasks back = await MineAsync(_mona);

        Assert.Equal([reviewed], Ids(waiting.WaitingOnOthers));
        Assert.Equal([newer], Ids(waiting.YourMove));
        Assert.Equal((reviewed, OwedKind.Review, false), (owed.Task.Id, owed.Owed, owed.IsAssigned));
        Assert.Equal([reviewed, newer], Ids(back.YourMove));
        Assert.True(back.YourMove[0].IsBack);
        Assert.Empty((await MineAsync(_sara)).YourMove);
    }

    [Fact]
    public async Task A_cancelled_review_brings_no_back_mark_and_one_of_two_approvals_keeps_the_task_waiting()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
        await RequestAsync(task, _sara, _lead);
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await DeliverableOfAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);

        Assert.Equal([task], Ids((await MineAsync(_mona)).WaitingOnOthers));

        await _mona.Reviews.CancelRequestAsync(task, Ct);

        Assert.False(Assert.Single((await MineAsync(_mona)).YourMove).IsBack);
    }

    [Fact]
    public async Task A_Decision_request_waits_on_others_until_decided()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which?", DeciderId = _sara.Id }, Ct);

        MyTasks waiting = await MineAsync(_mona);
        MyTaskRow owed = Assert.Single((await MineAsync(_sara)).YourMove);
        DecisionRequestView request = Assert.Single((await _sara.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _sara.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Flat" }, Ct);

        Assert.Equal([task], Ids(waiting.WaitingOnOthers));
        Assert.Equal(OwedKind.Decision, owed.Owed);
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
        long task = await TaskOfAsync(_mona, "Sketch");
        await RequestAsync(task, _sara);
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await DeliverableOfAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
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
        long first = await TaskOfAsync(_mona, "First");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await TaskOfAsync(_mona, "Second");
        Assert.Equal([second, first], Ids((await MineAsync(_mona)).YourMove));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await MoveAsync(_mona, (second, null));

        Assert.Equal([first, second], Ids((await MineAsync(_mona)).YourMove));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long third = await TaskOfAsync(_mona, "Third");
        Assert.Equal([third, first, second], Ids((await MineAsync(_mona)).YourMove));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await MoveAsync(_mona, (second, third));

        Assert.Equal([second, third, first], Ids((await MineAsync(_mona)).YourMove));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => MoveAsync(_sara, (first, null)));
    }

    [Fact]
    public async Task My_own_sections_hold_the_tasks_I_drag_into_them_in_order_and_removing_one_returns_its_tasks_to_Your_move()
    {
        long first = await TaskOfAsync(_mona, "First");
        long second = await TaskOfAsync(_mona, "Second");
        long third = await TaskOfAsync(_mona, "Third");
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
        long task = await TaskOfAsync(_sara, "Sketch");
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
        long task = await TaskOfAsync(_mona, "Sketch");
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_sara.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, _sara.Id), signal.SignalAsync);
        ChangeSignal other = new();
        await using IAsyncDisposable refused = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, _huda.Id), other.SignalAsync);

        await RequestAsync(task, _sara);

        await signal.WaitAsync();
        await other.AssertNoneAsync();
    }

    [Fact]
    public async Task The_Today_view_lists_my_late_and_due_tasks_the_answers_due_and_the_late_Intake_of_teams_I_lead_directly()
    {
        long late = await TaskOfAsync(_lead, "Late");
        long due = await TaskOfAsync(_lead, "Due");
        long later = await TaskOfAsync(_lead, "Later");
        long paused = await TaskOfAsync(_lead, "Paused");
        await RequestAsync(paused, _mona);
        long reviewed = await TaskOfAsync(_mona, "Reviewed");
        await RequestAsync(reviewed, _lead);
        long waiting = await _sara.QuickAddAsync(_project, "Waiting");
        await _sara.AssignTeamAsync(waiting, _art);
        long below = await _workspace.CreateTeamAsync("Comics", _art);
        long belowWaiting = await _sara.QuickAddAsync(_project, "Below");
        await _sara.AssignTeamAsync(belowWaiting, below);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));
        await SetDueAsync(late, Today.AddDays(-1));
        await SetDueAsync(due, Today);
        await SetDueAsync(later, Today.AddDays(1));
        await SetDueAsync(paused, Today.AddDays(-1));

        TodayView today = await Work(_lead).GetTodayAsync(Ct);

        Assert.Equal([(late, true), (due, false)], today.Tasks.Select(task => (task.TaskId, task.IsLate)));
        Assert.Equal([(reviewed, OwedKind.Review, true)], today.Answers.Select(answer => (answer.TaskId, answer.Kind, answer.IsLate)));
        Assert.Equal([waiting], today.Intake.Select(item => item.TaskId));
        TodayView member = await Work(_huda).GetTodayAsync(Ct);
        Assert.Equal((0, 0, 0), (member.Tasks.Count, member.Answers.Count, member.Intake.Count));
    }

    [Fact]
    public async Task Moves_made_at_the_same_time_all_land()
    {
        long first = await TaskOfAsync(_mona, "First");
        long second = await TaskOfAsync(_mona, "Second");
        long third = await TaskOfAsync(_mona, "Third");

        await Task.WhenAll(MoveAsync(_mona, (first, null)), MoveAsync(_mona, (second, null)), MoveAsync(_mona, (third, null)));

        Assert.Equal(new[] { first, second, third }.Order(), Ids((await MineAsync(_mona)).YourMove).Order());
    }

    [Fact]
    public async Task A_task_keeps_waiting_while_any_deliverable_sits_with_reviewers_and_comes_back_only_once_nothing_does()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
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
        long reviewed = await TaskOfAsync(_mona, "Reviewed");
        long decided = await TaskOfAsync(_mona, "Decided");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = reviewed, Deliverables = [new DeliverableForm { TeamId = copy }] }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which?", TeamId = copy }, Ct);

        MyTasks leads = await MineAsync(copyLead);
        Assert.Empty((await MineAsync(writer)).YourMove);
        Assert.Equal([OwedKind.Review, OwedKind.Decision], leads.YourMove.Select(row => row.Owed!.Value).Order());
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));
        Assert.Equal(2, (await Work(copyLead).GetTodayAsync(Ct)).Answers.Count);

        await copyLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = reviewed, DeliverableId = await DeliverableOfAsync(reviewed), TargetId = writer.Id }, Ct);

        Assert.Equal([reviewed], Ids((await MineAsync(writer)).YourMove));
        Assert.Equal([decided], Ids((await MineAsync(copyLead)).YourMove));
    }

    [Fact]
    public async Task Today_lists_two_deliverables_owed_on_one_task_once()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
        await _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = task,
            Deliverables = [new DeliverableForm { Name = "Art", ReviewerIds = [_sara.Id] }, new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] }],
        }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(14));

        Assert.Equal([task], (await Work(_sara).GetTodayAsync(Ct)).Answers.Select(answer => answer.TaskId));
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
        await RequestAsync(task, _sara);
        await GiveAsync(_sara, (task, await DeliverableOfAsync(task), Verdict.Approve));

        Assert.Contains(await ItemsAsync(_huda, InboxQueue.WaitingOnOthers), item => item.Kind == NoticeKind.ReviewApproved);
    }

    [Fact]
    public async Task Live_updates_tell_a_person_of_their_My_Tasks_when_they_take_a_task_reorder_or_come_to_owe_an_answer()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch");
        long other = await TaskOfAsync(_mona, "Other");
        ChangeSignal mona = new();
        ChangeSignal sara = new();
        await using IAsyncDisposable monaWatch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _mona.Id), mona.SignalAsync);
        await using IAsyncDisposable saraWatch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);

        await _mona.AssignAsync(task, _mona.Id);
        await mona.WaitAsync();
        await sara.AssertNoneAsync();

        await MoveAsync(_mona, (other, null));
        await mona.WaitAsync();

        await RequestAsync(task, _sara);
        await sara.WaitAsync();
    }

    [Fact]
    public async Task A_review_asked_while_the_assignee_reorders_leaves_no_back_mark()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
        long other = await TaskOfAsync(_mona, "Other");
        await RequestAsync(task, _sara);
        await GiveAsync(_sara, (task, await DeliverableOfAsync(task), Verdict.RequestChanges));
        Assert.True((await MineAsync(_mona)).YourMove.Single(row => row.Task.Id == task).IsBack);
        long deliverable = await DeliverableOfAsync(task);

        await Task.WhenAll(MoveAsync(_mona, (other, null)), _huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = task, DeliverableId = deliverable }, Ct));

        Assert.False((await MineAsync(_mona)).WaitingOnOthers.Single().IsBack);
    }

    [Fact]
    public async Task Live_updates_tell_a_person_of_their_My_Tasks_when_an_answer_stops_or_starts_being_theirs()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Member));
        long task = await TaskOfAsync(_mona, "Decided");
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

    private async Task<long> TaskOfAsync(TestWorkspace.Member assignee, string name)
    {
        long task = await assignee.QuickAddAsync(_project, name);
        await assignee.AssignAsync(task, assignee.Id);
        return task;
    }

    private Task RequestAsync(long taskId, params TestWorkspace.Member[] reviewers) =>
        _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] }, Ct);

    private async Task<long> DeliverableOfAsync(long taskId) => (await _mona.Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables[0].Id;

    private Task GiveAsync(TestWorkspace.Member reviewer, (long TaskId, long DeliverableId, Verdict Verdict) verdict) =>
        reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = verdict.TaskId, DeliverableId = verdict.DeliverableId, Round = 1, Verdict = verdict.Verdict, Comment = "Note" }, Ct);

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
