using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.LiveUpdates;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class DependencyTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _sketch;
    private long _ink;
    private long _colour;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
        _ink = await _mona.QuickAddAsync(_project, "Ink the hero");
        _colour = await _mona.QuickAddAsync(_project, "Colour the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_may_change_either_task_and_reads_both_adds_retypes_and_removes_a_dependency_finish_to_start_by_default()
    {
        await Blocks(_mona, (_sketch, _ink));

        DependencyView blocking = Assert.Single((await Detail(_mona, _ink)).Dependencies.BlockingTasks);
        Assert.Equal(("Sketch the hero", DependencyType.FinishToStart, true, true), (blocking.Name, blocking.Type, blocking.IsOpen, blocking.CanChange));
        DependencyView blocked = Assert.Single((await Detail(_mona, _sketch)).Dependencies.BlockedTasks);
        Assert.Equal(("Ink the hero", DependencyType.FinishToStart), (blocked.Name, blocked.Type));

        await Dependencies(_huda).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _sketch, Type = DependencyType.StartToStart }, Ct);
        Assert.Equal(DependencyType.StartToStart, Assert.Single((await Detail(_mona, _sketch)).Dependencies.BlockedTasks).Type);

        await Dependencies(_mona).RemoveDependencyAsync(new DependencyLinkForm { TaskId = _sketch, OtherTaskId = _ink, Direction = DependencyDirection.Blocking }, Ct);
        Assert.Empty((await Detail(_mona, _ink)).Dependencies.BlockingTasks);
        Assert.Empty((await Detail(_mona, _sketch)).Dependencies.BlockedTasks);
    }

    [Fact]
    public async Task A_person_who_may_change_only_the_other_task_still_links_the_two_and_one_who_may_change_neither_is_refused()
    {
        await _mona.AssignTeamAsync(_ink, _engineering);
        await _lina.AssignAsync(_ink, _omar.Id);
        TestWorkspace.Member nora = await _workspace.AddPersonAsync("Nora Aziz");

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Dependencies(nora).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = _colour }, Ct));
        await Dependencies(_omar).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = _ink, Direction = DependencyDirection.Blocking }, Ct);

        Assert.Single((await Detail(_mona, _ink)).Dependencies.BlockingTasks);
        Assert.False((await Detail(_omar, _sketch)).CanEdit);
    }

    [Fact]
    public async Task A_person_who_may_change_only_the_other_end_sees_which_links_they_may_retype_and_remove_and_does()
    {
        await _mona.AssignTeamAsync(_ink, _engineering);
        await _lina.AssignAsync(_ink, _omar.Id);
        await Blocks(_mona, (_sketch, _ink));
        await Blocks(_mona, (_sketch, _colour));

        TaskDependencies seen = (await Detail(_omar, _sketch)).Dependencies;

        Assert.Equal([("Ink the hero", true), ("Colour the hero", false)], seen.BlockedTasks.Select(view => (view.Name!, view.CanChange)).OrderByDescending(view => view.Item1, StringComparer.Ordinal));
        await Dependencies(_omar).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = _ink, Direction = DependencyDirection.Blocking, Type = DependencyType.StartToStart }, Ct);
        Assert.Equal(DependencyType.StartToStart, Assert.Single((await Detail(_mona, _ink)).Dependencies.BlockingTasks).Type);
        await Dependencies(_omar).RemoveDependencyAsync(new DependencyLinkForm { TaskId = _sketch, OtherTaskId = _ink, Direction = DependencyDirection.Blocking }, Ct);
        Assert.Empty((await Detail(_mona, _ink)).Dependencies.BlockingTasks);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Dependencies(_omar).RemoveDependencyAsync(new DependencyLinkForm { TaskId = _sketch, OtherTaskId = _colour, Direction = DependencyDirection.Blocking }, Ct));
    }

    [Fact]
    public async Task Finding_a_task_to_link_lists_readable_tasks_by_name_without_words_and_narrows_with_them_leaving_out_the_task_itself()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        await _mona.QuickAddAsync(secretProject, "Merge teams");

        IReadOnlyList<SearchSuggestion> all = await Dependencies(_omar).FindLinkableAsync(new LinkableQuery { TaskId = _ink }, Ct);
        IReadOnlyList<SearchSuggestion> narrowed = await Dependencies(_omar).FindLinkableAsync(new LinkableQuery { TaskId = _ink, Text = "colour" }, Ct);

        Assert.Equal(["Colour the hero", "Sketch the hero"], all.Select(found => found.Name));
        Assert.Equal(["Colour the hero"], narrowed.Select(found => found.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Dependencies(_omar).FindLinkableAsync(new LinkableQuery { TaskId = _ink + 1000 }, Ct));
    }

    [Fact]
    public async Task A_list_row_counts_the_open_finish_to_start_blockers_so_a_list_can_ask_before_starting_or_completing()
    {
        await Blocks(_mona, (_sketch, _ink));
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _colour, Type = DependencyType.StartToStart }, Ct);

        Assert.Equal(1, await OpenBlockingCountOfAsync(_ink));
        Assert.Equal(0, await OpenBlockingCountOfAsync(_sketch));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);
        Assert.Equal(0, await OpenBlockingCountOfAsync(_ink));
    }

    [Fact]
    public async Task A_task_the_person_may_not_read_cannot_be_linked_and_shows_as_Private_task_with_only_whether_it_is_open()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await _mona.AssignTeamAsync(_ink, _engineering);
        await _lina.AssignAsync(_ink, _omar.Id);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Dependencies(_omar).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = secret }, Ct));
        await Blocks(_mona, (secret, _ink));

        DependencyView seen = Assert.Single((await Detail(_omar, _ink)).Dependencies.BlockingTasks);
        Assert.Equal((null, null, true, false), (seen.TaskId, seen.Name, seen.IsOpen, seen.CanChange));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = secret, Status = WorkStatus.Done }, Ct);
        Assert.False(Assert.Single((await Detail(_omar, _ink)).Dependencies.BlockingTasks).IsOpen);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Dependencies(_omar).RemoveDependencyAsync(new DependencyLinkForm { TaskId = _ink, OtherTaskId = secret }, Ct));
    }

    [Fact]
    public async Task A_circle_is_refused_whether_it_is_direct_or_through_other_tasks_and_a_task_cannot_wait_on_itself()
    {
        await Blocks(_mona, (_sketch, _ink));
        await Blocks(_mona, (_ink, _colour));

        await TestWorkspace.AssertRefusedAsync(Refusal.DependencyCycle, () => Blocks(_mona, (_ink, _sketch)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DependencyCycle, () => Blocks(_mona, (_colour, _sketch)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DependencyCycle, () => Blocks(_mona, (_sketch, _sketch)));
        await Blocks(_mona, (_sketch, _colour));
    }

    [Fact]
    public async Task A_task_has_at_most_thirty_dependencies_and_dependents_together_and_retyping_one_at_the_limit_is_allowed()
    {
        for (int index = 0; index < Dependency.MAX_PER_TASK / 2; index++)
        {
            await Blocks(_mona, (await _mona.QuickAddAsync(_project, $"Before {index}"), _ink));
            await Blocks(_mona, (_ink, await _mona.QuickAddAsync(_project, $"After {index}")));
        }

        long one = await _mona.QuickAddAsync(_project, "One too many");
        await TestWorkspace.AssertRefusedAsync(Refusal.DependencyLimitReached, () => Blocks(_mona, (one, _ink)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DependencyLimitReached, () => Blocks(_mona, (_ink, one)));
        Assert.Empty((await Detail(_mona, one)).Dependencies.BlockedTasks);

        DependencyView first = (await Detail(_mona, _ink)).Dependencies.BlockingTasks[0];
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = first.TaskId, Type = DependencyType.FinishToFinish }, Ct);
        Assert.Contains((await Detail(_mona, _ink)).Dependencies.BlockingTasks, view => view.Type == DependencyType.FinishToFinish);
    }

    [Fact]
    public async Task A_subtask_depends_on_its_parent_and_on_its_siblings()
    {
        long parent = await _mona.QuickAddAsync(_project, "Cover art");
        long first = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Outline" }, Ct);
        long second = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Colour" }, Ct);

        await Blocks(_mona, (parent, first));
        await Blocks(_mona, (first, second));

        Assert.Equal(["Cover art"], (await Detail(_mona, first)).Dependencies.BlockingTasks.Select(view => view.Name));
        Assert.Equal(["Outline"], (await Detail(_mona, second)).Dependencies.BlockingTasks.Select(view => view.Name));
    }

    [Fact]
    public async Task Starting_or_completing_a_task_that_waits_on_an_open_finish_to_start_task_is_not_refused_and_the_wait_is_counted()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await Blocks(_mona, (_sketch, _ink));
        await Blocks(_mona, (secret, _ink));
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _colour, Type = DependencyType.StartToStart }, Ct);
        Assert.Equal(2, (await Detail(_mona, _ink)).Dependencies.OpenBlockingCount);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.InProgress }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.Done }, Ct);

        Assert.Equal(WorkStatus.Done, (await Detail(_mona, _ink)).Status);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);
        Assert.Equal(1, (await Detail(_mona, _ink)).Dependencies.OpenBlockingCount);
        Assert.Equal(0, (await Detail(_mona, _sketch)).Dependencies.OpenBlockingCount);
    }

    [Fact]
    public async Task Adding_retyping_and_removing_are_in_both_tasks_history_and_a_reader_of_one_sees_the_other_as_Private_task()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await Blocks(_mona, (_sketch, _ink));
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _sketch, Type = DependencyType.FinishToFinish }, Ct);
        await Dependencies(_mona).RemoveDependencyAsync(new DependencyLinkForm { TaskId = _ink, OtherTaskId = _sketch }, Ct);
        await Blocks(_mona, (secret, _ink));

        Assert.Equal(
            [(ActivityKind.BlockingTaskAdded, "FinishToStart", "Merge teams"), (ActivityKind.BlockingTaskRemoved, "FinishToFinish", "Sketch the hero"),
                (ActivityKind.BlockingTaskTypeChanged, "FinishToFinish", "Sketch the hero"), (ActivityKind.BlockingTaskAdded, "FinishToStart", "Sketch the hero")],
            (await Activity(_mona, _ink)).Where(IsDependency).Select(entry => (entry.Kind, entry.From!, entry.To!)));
        Assert.Equal([ActivityKind.BlockedTaskRemoved, ActivityKind.BlockedTaskTypeChanged, ActivityKind.BlockedTaskAdded], (await Activity(_mona, _sketch)).Where(IsDependency).Select(entry => entry.Kind));
        Assert.Equal(ActivityKind.BlockedTaskAdded, Assert.Single(await Activity(_mona, secret), IsDependency).Kind);
        Assert.Null((await Activity(_omar, _ink)).First(entry => entry.Kind == ActivityKind.BlockingTaskAdded).To);
    }

    [Fact]
    public async Task The_assignee_is_told_in_Activity_when_someone_else_adds_or_retypes_to_an_open_finish_to_start_blocking_task_and_nobody_else_is()
    {
        await _mona.AssignTeamAsync(_ink, _engineering);
        await _lina.AssignAsync(_ink, _omar.Id);
        long other = await _mona.QuickAddAsync(_project, "Pencil the hero");

        await Dependencies(_omar).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _sketch }, Ct);
        Assert.Empty(await Told(_omar));

        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = other, Type = DependencyType.StartToStart }, Ct);
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = _colour, Type = DependencyType.FinishToStart }, Ct);
        Assert.Empty(await Told(_omar));

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _colour, Status = WorkStatus.Done }, Ct);
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _colour }, Ct);
        Assert.Empty(await Told(_omar));

        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = other, Type = DependencyType.FinishToStart }, Ct);
        InboxItemView retyped = Assert.Single(await Told(_omar));
        Assert.Equal((_ink, "⁨Mona Al-Saud⁩ made ⁨Ink the hero⁩ wait on a task that is still open"), (retyped.TaskId, retyped.Text));

        long third = await _mona.QuickAddAsync(_project, "Wash the hero");
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = third }, Ct);
        Assert.Equal(2, (await Told(_omar)).Count);
        Assert.Empty(await Told(_mona));
    }

    [Fact]
    public async Task A_task_with_no_assignee_or_a_closed_task_tells_nobody()
    {
        await Blocks(_mona, (_sketch, _ink));
        await _mona.AssignAsync(_colour, _huda.Id);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _colour, Status = WorkStatus.Done }, Ct);
        await Blocks(_mona, (_sketch, _colour));

        foreach (TestWorkspace.Member member in new[] { _mona, _huda, _lina, _omar })
            Assert.Empty(await Told(member));
    }

    [Fact]
    public async Task Deleting_a_task_removes_its_dependencies_for_good_with_its_subtasks_and_a_restore_does_not_bring_them_back()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _ink, Name = "Outline" }, Ct);
        await Blocks(_mona, (_sketch, _ink));
        await Blocks(_mona, (child, _colour));

        await Deletion(_mona).DeleteTaskAsync(_ink, Ct);

        Assert.Empty((await Detail(_mona, _sketch)).Dependencies.BlockedTasks);
        Assert.Empty((await Detail(_mona, _colour)).Dependencies.BlockingTasks);
        await Deletion(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _ink }, Ct);
        Assert.Empty((await Detail(_mona, _ink)).Dependencies.BlockingTasks);
        Assert.Empty((await Detail(_mona, _sketch)).Dependencies.BlockedTasks);
    }

    [Fact]
    public async Task Merging_a_duplicate_moves_its_dependencies_to_the_surviving_task_and_drops_those_that_would_link_a_task_to_itself_or_repeat_one()
    {
        long duplicate = await DuplicateAsync();
        await Blocks(_mona, (_colour, duplicate));
        await Dependencies(_mona).SetDependencyAsync(new DependencyForm { TaskId = duplicate, OtherTaskId = _ink, Direction = DependencyDirection.Blocking, Type = DependencyType.StartToFinish }, Ct);
        await Blocks(_mona, (duplicate, _sketch));
        await Blocks(_mona, (_colour, _sketch));

        await Intake(_lina).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _sketch }, Ct);

        TaskDependencies sketch = (await Detail(_mona, _sketch)).Dependencies;
        Assert.Equal(["Colour the hero"], sketch.BlockingTasks.Select(view => view.Name));
        Assert.Equal([("Ink the hero", DependencyType.StartToFinish)], sketch.BlockedTasks.Select(view => (view.Name!, view.Type)));
        TaskDependencies left = (await Detail(_mona, duplicate)).Dependencies;
        Assert.Equal((0, 0), (left.BlockingTasks.Count, left.BlockedTasks.Count));
        Assert.Equal(["Sketch the hero"], (await Detail(_mona, _ink)).Dependencies.BlockingTasks.Select(view => view.Name));
    }

    [Fact]
    public async Task Merging_a_duplicate_drops_a_dependency_that_would_make_a_circle()
    {
        long duplicate = await DuplicateAsync();
        long pencil = await _mona.QuickAddAsync(_project, "Pencil the hero");
        await Blocks(_mona, (pencil, duplicate));
        await Blocks(_mona, (_sketch, pencil));

        await Intake(_lina).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _sketch }, Ct);

        TaskDependencies sketch = (await Detail(_mona, _sketch)).Dependencies;
        Assert.Empty(sketch.BlockingTasks);
        Assert.Equal(["Pencil the hero"], sketch.BlockedTasks.Select(view => view.Name));
    }

    [Fact]
    public async Task Merging_a_duplicate_drops_the_dependencies_that_would_take_the_surviving_task_past_the_limit()
    {
        long duplicate = await DuplicateAsync();
        long early = await _mona.QuickAddAsync(_project, "Early");
        long late = await _mona.QuickAddAsync(_project, "Late");
        for (int index = 0; index < Dependency.MAX_PER_TASK - 1; index++)
            await Blocks(_mona, (await _mona.QuickAddAsync(_project, $"Before {index}"), _sketch));

        await Blocks(_mona, (early, duplicate));
        await Blocks(_mona, (duplicate, late));
        await Intake(_lina).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _sketch }, Ct);

        TaskDependencies sketch = (await Detail(_mona, _sketch)).Dependencies;
        Assert.Equal(Dependency.MAX_PER_TASK, sketch.BlockingTasks.Count + sketch.BlockedTasks.Count);
        Assert.Equal(1, sketch.BlockingTasks.Count(view => view.Name == "Early") + sketch.BlockedTasks.Count(view => view.Name == "Late"));
    }

    [Fact]
    public async Task Two_people_closing_a_circle_from_both_ends_at_once_leave_one_dependency()
    {
        const int races = 5;
        for (int race = 0; race < races; race++)
        {
            long first = await _mona.QuickAddAsync(_project, $"First {race}");
            long second = await _mona.QuickAddAsync(_project, $"Second {race}");

            Refusal?[] outcomes = await Task.WhenAll(
                Outcome(Blocks(_mona, (first, second))),
                Outcome(Blocks(_huda, (second, first))));

            Assert.Equal([null, Refusal.DependencyCycle], outcomes.Order());
        }
    }

    [Fact]
    public async Task A_dependency_change_reaches_members_watching_either_task()
    {
        ChangeSignal onSketch = new();
        ChangeSignal onInk = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable sketchWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _sketch), onSketch.SignalAsync);
        await using IAsyncDisposable inkWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _ink), onInk.SignalAsync);

        await Blocks(_mona, (_sketch, _ink));

        await onSketch.WaitAsync();
        await onInk.WaitAsync();
    }

    [Fact]
    public async Task An_agent_changes_dependencies_both_ways_with_a_type_and_reads_them_with_get_task()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await _mona.AssignTeamAsync(_ink, _engineering);
        await _lina.AssignAsync(_ink, _omar.Id);
        await Blocks(_mona, (secret, _ink));
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser)).AccessToken);

        await agent.CallOkAsync("change_dependencies", new
        {
            change = new
            {
                taskId = _ink,
                add = new object[] { new { otherTaskId = _sketch }, new { otherTaskId = _colour, direction = "Blocking", type = "StartToStart" } },
            },
        });
        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _ink });

        Assert.Equal([("Sketch the hero", DependencyType.FinishToStart, true), ("Private task", DependencyType.FinishToStart, true)],
            read.BlockingTasks.Select(link => (link.Name, link.Type, link.IsOpen)).OrderByDescending(link => link.Name, StringComparer.Ordinal));
        Assert.Equal([("Colour the hero", DependencyType.StartToStart)], read.BlockedTasks.Select(link => (link.Name, link.Type)));
        Assert.Null(read.BlockingTasks.Single(link => link.Name == "Private task").TaskId);

        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = _ink, remove = new[] { new { otherTaskId = _sketch } } } });
        Assert.DoesNotContain((await agent.ReadAsync<AgentTask>("get_task", new { taskId = _ink })).BlockingTasks, link => link.Name == "Sketch the hero");
    }

    private async Task<int> OpenBlockingCountOfAsync(long task) =>
        (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == task).OpenBlockingCount;

    private async Task<long> DuplicateAsync()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Sketch the hero again");
        await _mona.AssignTeamAsync(duplicate, _engineering);
        return duplicate;
    }

    private static bool IsDependency(ActivityView entry) => entry.Kind is >= ActivityKind.BlockingTaskAdded and <= ActivityKind.BlockedTaskRemoved;

    private static async Task<Refusal?> Outcome(Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private Task Blocks(TestWorkspace.Member member, (long Blocking, long Blocked) link) =>
        Dependencies(member).SetDependencyAsync(new DependencyForm { TaskId = link.Blocked, OtherTaskId = link.Blocking }, Ct);

    private IDependencyService Dependencies(TestWorkspace.Member member) => _workspace.Server.Api<IDependencyService>(member.Browser);

    private IDeletionService Deletion(TestWorkspace.Member member) => _workspace.Server.Api<IDeletionService>(member.Browser);

    private IIntakeService Intake(TestWorkspace.Member member) => _workspace.Server.Api<IIntakeService>(member.Browser);

    private static Task<TaskDetail> Detail(TestWorkspace.Member member, long task) => member.Tasks.GetTaskAsync(task, Ct);

    private async Task<IReadOnlyList<ActivityView>> Activity(TestWorkspace.Member member, long task) =>
        await _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(task, Ct);

    private async Task<IReadOnlyList<InboxItemView>> Told(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.BlockingTaskAdded).ToList();
}
