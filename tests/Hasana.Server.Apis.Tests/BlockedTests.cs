using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class BlockedTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;
    private long _project;
    private long _sketch;
    private long _ink;
    private long _paint;

    private DateOnly Today => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _sketch = await TaskOfAsync(_mona, "Sketch");
        _ink = await TaskOfAsync(_mona, "Ink");
        _paint = await TaskOfAsync(_sara, "Paint");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_blocked_task_waits_and_returns_as_back_to_you_when_the_last_blocking_task_closes_and_waits_again_when_one_reopens()
    {
        await BlocksAsync(_sketch, _paint);
        await BlocksAsync(_ink, _paint);

        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));

        await SetAsync(_sketch, WorkStatus.Done);
        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));

        await SetAsync(_ink, WorkStatus.Done);
        MyTasks back = await MineAsync(_sara);
        Assert.Empty(back.WaitingOnOthers);
        Assert.True(Assert.Single(back.YourMove).IsBack);

        await SetAsync(_ink, WorkStatus.ToDo);
        MyTasks again = await MineAsync(_sara);
        Assert.False(Assert.Single(again.WaitingOnOthers).IsBack);
        Assert.Empty(again.YourMove);
    }

    [Fact]
    public async Task An_agents_call_that_makes_the_tasks_of_two_people_wait_tells_each_of_their_own_and_takes_back_both_marks()
    {
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        long print = await TaskOfAsync(huda, "Print");
        await _mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = _project, ShiftMode = ShiftMode.None }, Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_ink, Today.AddDays(7)), Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(print, Today.AddDays(1)), Ct);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

        await MakeWaitOnAsync(_ink);

        Assert.Equal((1, 0), await ToldAsync(_sara));
        Assert.Equal((0, 1), await ToldAsync(huda));
        await SetAsync(_ink, WorkStatus.Done);
        await AssertBackAsync(true);
        await SetAsync(_ink, WorkStatus.ToDo);
        await AssertBackAsync(false);
        await SetAsync(_ink, WorkStatus.Done);
        await AssertBackAsync(true);
        await MakeWaitOnAsync(_sketch);
        await AssertBackAsync(false);

        Task MakeWaitOnAsync(long blocking) => agent.CallOkAsync("change_dependencies", new
        {
            change = new { taskId = blocking, add = new[] { new { otherTaskId = _paint, direction = "Blocking" }, new { otherTaskId = print, direction = "Blocking" } } },
        });

        async Task<(int Plain, int InConflict)> ToldAsync(TestWorkspace.Member person) =>
            (await _workspace.ToldAsync(person, NoticeKind.BlockingTaskAdded), await _workspace.ToldAsync(person, NoticeKind.BlockingTaskAddedInConflict));

        async Task AssertBackAsync(bool isBack)
        {
            foreach (TestWorkspace.Member person in new[] { _sara, huda })
            {
                MyTasks mine = await MineAsync(person);
                Assert.Equal(isBack, Assert.Single(isBack ? mine.YourMove : mine.WaitingOnOthers).IsBack);
            }
        }
    }

    [Fact]
    public async Task The_assignee_is_told_in_waiting_on_others_of_each_finish_to_start_completion_but_not_of_their_own_or_of_other_types()
    {
        long colour = await TaskOfAsync(_mona, "Colour");
        await BlocksAsync(_sketch, _paint);
        await BlocksAsync(_ink, _paint);
        await TypedAsync(new DependencyForm { TaskId = _paint, OtherTaskId = colour, Type = DependencyType.FinishToFinish });

        await SetAsync(colour, WorkStatus.Done);
        Assert.Empty(await CompletedAsync(_sara));
        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));

        await SetAsync(_sketch, WorkStatus.Done);
        InboxItemView told = Assert.Single(await CompletedAsync(_sara));
        Assert.Equal(_paint, told.TaskId);

        await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.Done }, Ct);
        Assert.Single(await CompletedAsync(_sara));
    }

    [Fact]
    public async Task A_task_that_still_waits_on_reviewers_does_not_come_back_when_its_blocking_task_closes_and_back_again_only_once_nothing_holds_it()
    {
        await BlocksAsync(_sketch, _paint);
        await _sara.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _paint, Deliverables = [new DeliverableForm { ReviewerIds = [_mona.Id] }] }, Ct);

        await SetAsync(_sketch, WorkStatus.Done);
        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));

        await SetAsync(_sketch, WorkStatus.ToDo);
        long deliverable = (await _sara.Tasks.GetTaskAsync(_paint, Ct)).Review!.Deliverables[0].Id;
        await _mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _paint, DeliverableId = deliverable, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Again" }, Ct);
        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));

        await SetAsync(_sketch, WorkStatus.Done);
        Assert.True(Assert.Single((await MineAsync(_sara)).YourMove).IsBack);
    }

    [Fact]
    public async Task Removing_retyping_or_deleting_a_blocking_task_frees_the_task_without_marking_it_and_tells_nobody()
    {
        await BlocksAsync(_sketch, _paint);
        await BlocksAsync(_ink, _paint);

        await TypedAsync(new DependencyForm { TaskId = _paint, OtherTaskId = _sketch, Type = DependencyType.StartToStart });
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_ink, Ct);

        MyTasks mine = await MineAsync(_sara);
        Assert.False(Assert.Single(mine.YourMove).IsBack);
        Assert.Empty(await CompletedAsync(_sara));
    }

    [Fact]
    public async Task Merging_a_blocking_task_into_an_open_one_keeps_the_wait_and_into_a_closed_one_completes_it()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Sketch again");
        await _mona.AssignTeamAsync(duplicate, _art);
        await BlocksAsync(duplicate, _paint);
        IIntakeService intake = _workspace.Server.Api<IIntakeService>(_mona.Browser);

        await intake.MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _sketch }, Ct);
        Assert.Equal([_paint], Ids((await MineAsync(_sara)).WaitingOnOthers));
        Assert.Empty(await CompletedAsync(_sara));

        await SetAsync(_sketch, WorkStatus.Done);
        Assert.True(Assert.Single((await MineAsync(_sara)).YourMove).IsBack);
    }

    [Fact]
    public async Task Merging_a_blocked_duplicate_into_a_task_that_is_back_to_you_takes_the_mark_off()
    {
        await BlocksAsync(_sketch, _paint);
        await SetAsync(_sketch, WorkStatus.Done);
        long duplicate = await _mona.QuickAddAsync(_project, "Paint again");
        await _mona.AssignTeamAsync(duplicate, _art);
        await BlocksAsync(_ink, duplicate);

        await _workspace.Server.Api<IIntakeService>(_mona.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _paint }, Ct);

        Assert.False(Assert.Single((await MineAsync(_sara)).WaitingOnOthers).IsBack);
    }

    [Fact]
    public async Task Two_blocking_tasks_closing_at_once_still_bring_the_task_back()
    {
        for (int round = 0; round < 5; round++)
        {
            long first = await TaskOfAsync(_mona, $"First {round}");
            long second = await TaskOfAsync(_mona, $"Second {round}");
            long waiting = await TaskOfAsync(_sara, $"Waiting {round}");
            await BlocksAsync(first, waiting);
            await BlocksAsync(second, waiting);

            await Task.WhenAll(SetAsync(first, WorkStatus.Done), SetAsync(second, WorkStatus.Done));

            Assert.True((await MineAsync(_sara)).YourMove.Single(row => row.Task.Id == waiting).IsBack);
        }
    }

    [Fact]
    public async Task Closing_a_blocking_task_tells_the_blocked_tasks_watchers_and_its_assignees_my_tasks()
    {
        await BlocksAsync(_sketch, _paint);
        ChangeSignal task = new();
        ChangeSignal mine = new();
        await using IAsyncDisposable onTask = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _paint), task.SignalAsync);
        await using IAsyncDisposable onMine = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), mine.SignalAsync);

        await SetAsync(_sketch, WorkStatus.Done);

        await task.WaitAsync();
        await mine.WaitAsync();
    }

    [Fact]
    public async Task Being_blocked_never_pauses_the_due_date()
    {
        DateOnly due = Today.AddDays(2);
        await _sara.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _paint, PersonId = _sara.Id, DueDate = due }, Ct);
        await BlocksAsync(_sketch, _paint);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(10));
        await SetAsync(_sketch, WorkStatus.Done);

        TaskDetail detail = await _sara.Tasks.GetTaskAsync(_paint, Ct);
        Assert.Equal(due, detail.DueDate);
        Assert.Null(detail.Pause);
    }

    [Fact]
    public async Task Blocked_and_blocking_conditions_match_open_tasks_counting_blocking_tasks_the_reader_cannot_read()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (legal, TeamRole.Lead));
        long hidden = await lina.CreateProjectAsync("Secret", (legal, ItemVisibility.Private));
        long secret = await lina.QuickAddAsync(hidden, "Contract");
        await Dependencies(lina).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = secret }, Ct);
        await BlocksAsync(_sketch, _paint);
        await TypedAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = _ink, Type = DependencyType.StartToStart });
        await TaskOfAsync(_sara, "Frame");

        Assert.Equal([_ink, _paint], await FindAsync(Flag(FilterField.Blocked)));
        Assert.Equal([_sketch], await FindAsync(Flag(FilterField.Blocking)));
        Assert.Contains(_sketch, await FindAsync(Flag(FilterField.Blocked, isNo: true)));
        MyTasks blockedOnly = await Work(_sara).GetMyTasksAsync(new MyTasksQuery { Where = Flag(FilterField.Blocked) }, Ct);
        Assert.Equal([_paint], Ids(blockedOnly.WaitingOnOthers));
        Assert.Empty(blockedOnly.YourMove);

        await SetAsync(_sketch, WorkStatus.Done);
        Assert.Equal([_ink], await FindAsync(Flag(FilterField.Blocked)));
        Assert.Empty(await FindAsync(Flag(FilterField.Blocking)));
    }

    private static FilterGroup Flag(FilterField field, bool isNo = false) => new() { Conditions = [new FilterCondition { Field = field, Operator = FilterOperator.Is, IsNo = isNo }] };

    private static long[] Ids(IEnumerable<MyTaskRow> rows) => rows.Select(row => row.Task.Id).ToArray();

    private IMyWorkService Work(TestWorkspace.Member member) => _workspace.Server.Api<IMyWorkService>(member.Browser);

    private Task<MyTasks> MineAsync(TestWorkspace.Member member) => Work(member).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private IDependencyService Dependencies(TestWorkspace.Member member) => _workspace.Server.Api<IDependencyService>(member.Browser);

    private Task BlocksAsync(long blocking, long blocked) => TypedAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking });

    private Task TypedAsync(DependencyForm form) => Dependencies(_mona).SetDependencyAsync(form, Ct);

    private Task SetAsync(long task, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = status }, Ct);

    private async Task<long[]> FindAsync(FilterGroup filter) =>
        (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Where = filter }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task<List<InboxItemView>> CompletedAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Where(item => item.Kind == NoticeKind.BlockingTaskCompleted).ToList();

    private async Task<long> TaskOfAsync(TestWorkspace.Member assignee, string name)
    {
        long task = await assignee.QuickAddAsync(_project, name);
        await assignee.AssignAsync(task, assignee.Id);
        return task;
    }
}
