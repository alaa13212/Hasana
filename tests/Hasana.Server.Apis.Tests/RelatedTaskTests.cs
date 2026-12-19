using Hasana.Application.Activity;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class RelatedTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly DUE = new(2026, 12, 28);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RecordingChangePublisher _publisher = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dana = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _release;
    private long _hero;

    /// <summary>Mona works on Art's projects, Lina leads Engineering, Dana is in Engineering, Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.Changes(_publisher));
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _dana = await _workspace.AddPersonToAsync("Dana Omar", (_engineering, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _release = await _mona.QuickAddAsync(_project, "Ship the spring release");
        _hero = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Relating_two_tasks_shows_each_on_the_other_and_in_both_histories_and_changes_nothing_else()
    {
        long cape = await _mona.QuickAddAsync(_project, "Rig the cape");
        await _mona.AssignAsync(_hero, _mona.Id);
        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = _hero, DueDate = DUE }, Ct);

        await RelateAsync(_mona, (_release, _hero));
        await RelateAsync(_mona, (_release, _hero));
        await RelateAsync(_mona, (cape, _release));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _release, Status = WorkStatus.Done }, Ct);

        Assert.Equal([_hero, cape], (await Related(_mona, _release)).Items.Select(item => item.Id!.Value).Order());
        Assert.Equal([_release], (await Related(_mona, _hero)).Items.Select(item => item.Id!.Value));
        TaskDetail hero = await _mona.Tasks.GetTaskAsync(_hero, Ct);
        Assert.Equal((WorkStatus.ToDo, DUE, 0), (hero.Status, hero.DueDate, hero.ManualPushCount));
        Assert.Equal([ActivityKind.RelatedTaskAdded], (await ActivityAsync(_hero)).Where(entry => entry.Kind == ActivityKind.RelatedTaskAdded).Select(entry => entry.Kind));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Ship the spring release" });
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Sketch the hero" });

        await UnrelateAsync(_mona, (_hero, _release));
        await UnrelateAsync(_mona, (_hero, _release));

        Assert.Equal([cape], (await Related(_mona, _release)).Items.Select(item => item.Id!.Value));
        Assert.Empty((await Related(_mona, _hero)).Items);
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskRemoved, To: "Ship the spring release" });
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskRemoved, To: "Sketch the hero" });
    }

    [Fact]
    public async Task Anyone_who_may_change_either_task_and_read_the_other_relates_them_across_teams_and_projects()
    {
        long engineeringProject = await _lina.CreateProjectAsync("Platform", _engineering);
        long platform = await _lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");
        long secretProject = await _lina.CreateProjectAsync("Reorganisation", (_engineering, ProjectVisibility.Private));
        long secret = await _lina.QuickAddAsync(secretProject, "Merge teams");

        await RelateAsync(_mona, (_hero, platform));
        await RelateAsync(_lina, (platform, _release));

        Assert.Equal([_release, _hero], (await Related(_mona, platform)).Items.Select(item => item.Id!.Value).Order());
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => RelateAsync(_omar, (_hero, _release)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_mona, (_hero, secret)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_omar, (secret, _hero)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_mona, (_hero, 0)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => UnrelateAsync(_omar, (_hero, platform)));
        Assert.Equal([_release, _hero], (await Related(_mona, platform)).Items.Select(item => item.Id!.Value).Order());
    }

    [Fact]
    public async Task A_task_is_never_related_to_itself_its_parent_or_its_subtasks_at_any_depth()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);

        foreach ((long task, long other) in new[] { (_hero, _hero), (_hero, child), (child, _hero), (_hero, grandchild), (grandchild, _hero), (child, grandchild) })
            await TestWorkspace.AssertRefusedAsync(Refusal.RelatedToOwnSubtask, () => RelateAsync(_mona, (task, other)));

        await RelateAsync(_mona, (child, _release));
        Assert.Empty((await Related(_mona, _hero)).Items);
    }

    [Fact]
    public async Task A_task_has_at_most_a_hundred_related_tasks_whichever_side_asks()
    {
        List<long> many = [];
        for (int index = 0; index < RelatedTask.MAX_PER_TASK; index++)
            many.Add(await _mona.QuickAddAsync(_project, $"Part {index}"));

        foreach (long part in many)
            await RelateAsync(_mona, (_release, part));

        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedLimitReached, () => RelateAsync(_mona, (_release, _hero)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedLimitReached, () => RelateAsync(_mona, (_hero, _release)));
        await RelateAsync(_mona, (_release, many[0]));
        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_mona, _release)).Items.Count);

        await UnrelateAsync(_mona, (_release, many[0]));
        await RelateAsync(_mona, (_hero, _release));
        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_mona, _release)).Items.Count);
    }

    [Fact]
    public async Task Related_tasks_list_open_ones_by_due_date_then_undated_then_completed_newest_first_then_private_and_count_only_readable_ones()
    {
        long soon = await DatedAsync("Soon", DUE);
        long later = await DatedAsync("Later", DUE.AddDays(7));
        long undated = await _mona.QuickAddAsync(_project, "Undated");
        long first = await DatedAsync("Finished first", DUE);
        long second = await DatedAsync("Finished second", DUE);
        long secretProject = await _lina.CreateProjectAsync("Reorganisation", (_engineering, ProjectVisibility.Private));
        long secret = await _lina.QuickAddAsync(secretProject, "Merge teams");
        foreach (long task in new[] { later, first, undated, secret, second, soon })
            await RelateAsync(task == secret ? _lina : _mona, (_release, task));

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = first, Status = WorkStatus.Done }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = second, Status = WorkStatus.Done }, Ct);

        RelatedTasksView seen = await Related(_mona, _release);
        Assert.Equal([soon, later, undated, second, first], seen.Items.Take(5).Select(item => item.Id!.Value));
        Assert.Equal((null, true, null, 2, 5), (seen.Items[5].Name, seen.Items[5].IsPrivate, seen.Items[5].Id, seen.CompletedCount, seen.ReadableCount));
        RelatedTasksView outsider = await Related(_omar, _release);
        Assert.Equal((2, 5, null), (outsider.CompletedCount, outsider.ReadableCount, outsider.Items[5].Id));
        RelatedTasksView engineer = await Related(_lina, _release);
        Assert.Equal(("Merge teams", 2, 6), (engineer.Items.Single(item => item.Id == secret).Name, engineer.CompletedCount, engineer.ReadableCount));
    }

    [Fact]
    public async Task A_related_task_the_reader_may_not_read_shows_as_private_with_nothing_else_unless_they_may_change_the_task()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await RelateAsync(_mona, (secret, _hero));

        RelatedTaskView hidden = Assert.Single((await Related(_omar, _hero)).Items);
        Assert.Equal((null, null, null, true), (hidden.Id, hidden.Name, hidden.Status, hidden.IsPrivate));
        Assert.Equal((0, 0), ((await Related(_omar, _hero)).CompletedCount, (await Related(_omar, _hero)).ReadableCount));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Merge teams" });
        Assert.Contains(await ActivityForAsync(_omar, _hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: null });

        await _mona.AssignTeamAsync(_hero, _engineering);
        await _lina.AssignAsync(_hero, _dana.Id);
        RelatedTaskView forAssignee = Assert.Single((await Related(_dana, _hero)).Items);
        Assert.Equal((null, null, true, true), (forAssignee.Id, forAssignee.Name, forAssignee.IsPrivate, forAssignee.CanRemove));

        await UnrelateAsync(_dana, (_hero, secret));

        Assert.Empty((await Related(_dana, _hero)).Items);
    }

    [Fact]
    public async Task Deleting_either_task_removes_the_link_for_good_and_a_restore_does_not_bring_it_back()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        await RelateAsync(_mona, (_hero, _release));
        await RelateAsync(_mona, (child, _release));
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

        await deletion.DeleteTaskAsync(_hero, Ct);

        Assert.Empty((await Related(_mona, _release)).Items);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _hero }, Ct);
        Assert.Empty((await Related(_mona, _release)).Items);
        Assert.Empty((await Related(_mona, _hero)).Items);
        Assert.Empty((await Related(_mona, child)).Items);
    }

    [Fact]
    public async Task Deleting_a_project_removes_the_links_of_its_tasks()
    {
        long elsewhere = await _lina.CreateProjectAsync("Platform", _engineering);
        long platform = await _lina.QuickAddAsync(elsewhere, "Upgrade the renderer");
        await RelateAsync(_lina, (platform, _hero));

        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).DeleteProjectAsync(_project, Ct);

        Assert.Empty((await Related(_lina, platform)).Items);
    }

    [Fact]
    public async Task Merging_a_duplicate_moves_its_links_to_the_original_and_drops_those_that_cannot_be_kept()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Draw the hero");
        await _mona.AssignTeamAsync(duplicate, _engineering);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long already = await _mona.QuickAddAsync(_project, "Rig the cape");
        foreach (long other in new[] { _release, child, already, _hero })
            await RelateAsync(_mona, (duplicate, other));

        await RelateAsync(_mona, (_hero, already));

        await _workspace.Server.Api<IIntakeService>(_lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        Assert.Empty((await Related(_mona, duplicate)).Items);
        Assert.Equal([_release, already], (await Related(_mona, _hero)).Items.Select(item => item.Id!.Value).Order());
        Assert.Equal([_hero], (await Related(_mona, _release)).Items.Select(item => item.Id!.Value));
        Assert.Empty((await Related(_mona, child)).Items);
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Sketch the hero" });
    }

    [Fact]
    public async Task A_reader_may_take_off_a_link_when_they_may_change_either_task_and_read_the_other()
    {
        long engineeringProject = await _lina.CreateProjectAsync("Platform", _engineering);
        long platform = await _lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");
        await RelateAsync(_mona, (_hero, platform));
        await RelateAsync(_mona, (_hero, _release));

        RelatedTasksView seen = await Related(_lina, _hero);

        Assert.Equal([(platform, true), (_release, false)], seen.Items.OrderBy(item => item.Id == platform ? 0 : 1).Select(item => (item.Id!.Value, item.CanRemove)));
        Assert.DoesNotContain(true, (await Related(_omar, _hero)).Items.Select(item => item.CanRemove));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => UnrelateAsync(_lina, (_hero, _release)));

        await UnrelateAsync(_lina, (_hero, platform));

        Assert.Equal([_release], (await Related(_mona, _hero)).Items.Select(item => item.Id!.Value));
    }

    [Fact]
    public async Task Merging_a_duplicate_reaches_the_pages_of_the_tasks_it_moves_links_between()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Draw the hero");
        await _mona.AssignTeamAsync(duplicate, _engineering);
        await RelateAsync(_mona, (duplicate, _release));
        LiveItem releasePage = new(LiveItemKind.Task, _release);
        await _publisher.WaitForAsync(items => items.Contains(releasePage), Ct);
        int before = _publisher.Items.Count(item => item == releasePage);

        await _workspace.Server.Api<IIntakeService>(_lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        await _publisher.WaitForAsync(items => items.Count(item => item == releasePage) > before, Ct);
    }

    [Fact]
    public async Task Merging_a_duplicate_keeps_at_most_a_hundred_links_on_the_original()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Draw the hero");
        await _mona.AssignTeamAsync(duplicate, _engineering);
        for (int index = 0; index < 60; index++)
        {
            await RelateAsync(_mona, (duplicate, await _mona.QuickAddAsync(_project, $"Duplicate part {index}")));
            await RelateAsync(_mona, (_hero, await _mona.QuickAddAsync(_project, $"Original part {index}")));
        }

        await _workspace.Server.Api<IIntakeService>(_lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_mona, _hero)).Items.Count);
        Assert.Empty((await Related(_mona, duplicate)).Items);
    }

    [Fact]
    public async Task Suggesting_tasks_for_the_related_operator_lists_tasks_by_name_when_nothing_is_typed()
    {
        IReadOnlyList<SearchSuggestion> found = await _workspace.Server.Api<ISearchService>(_mona.Browser).SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related }, Ct);

        Assert.Equal(["Ship the spring release", "Sketch the hero"], found.Select(task => task.Name).Order());
    }

    [Fact]
    public async Task Related_to_is_a_filter_condition_that_finds_tasks_anywhere_and_names_only_what_the_reader_may_read()
    {
        long cape = await _mona.QuickAddAsync(_project, "Rig the cape");
        long lone = await _mona.QuickAddAsync(_project, "Lone task");
        long secretProject = await _lina.CreateProjectAsync("Reorganisation", (_engineering, ProjectVisibility.Private));
        long secret = await _lina.QuickAddAsync(secretProject, "Merge teams");
        await RelateAsync(_mona, (_release, _hero));
        await RelateAsync(_mona, (_release, cape));
        await RelateAsync(_lina, (secret, lone));

        Assert.Equal([_hero, cape], await FindAsync(_mona, Related(FilterOperator.Is, _release)));
        Assert.Equal([_release], await FindAsync(_mona, Related(FilterOperator.Is, _hero, cape)));
        Assert.Equal([_release, _hero, cape], await FindAsync(_mona, Related(FilterOperator.IsNotEmpty)));
        Assert.Empty(await FindAsync(_omar, Related(FilterOperator.Is, secret)));
        Assert.Contains(lone, await FindAsync(_lina, Related(FilterOperator.IsNotEmpty)));
        Assert.DoesNotContain(lone, await FindAsync(_omar, Related(FilterOperator.IsNotEmpty)));

        ISearchService search = _workspace.Server.Api<ISearchService>(_omar.Browser);
        Assert.Equal(["Rig the cape"], (await search.SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = "cape" }, Ct)).Select(found => found.Name));
        Assert.Empty(await search.SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = "merge" }, Ct));
        SearchNames names = await search.NameAsync(new SearchNameForm { Where = new FilterGroup { Conditions = [Related(FilterOperator.Is, cape, secret)] } }, Ct);
        Assert.Equal(("Rig the cape", null), (names.NameOf(FilterValueType.Task, cape), names.NameOf(FilterValueType.Task, secret)));
    }

    [Fact]
    public async Task Finding_a_task_to_relate_leaves_out_itself_its_parent_and_subtasks_and_those_already_related()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Hero colours" }, Ct);
        long related = await _mona.QuickAddAsync(_project, "Hero cape");
        long free = await _mona.QuickAddAsync(_project, "Hero mask");
        long secretProject = await _lina.CreateProjectAsync("Reorganisation", (_engineering, ProjectVisibility.Private));
        await _lina.QuickAddAsync(secretProject, "Hero secret");
        await RelateAsync(_mona, (_hero, related));

        IReadOnlyList<SearchSuggestion> found = await Api(_mona).FindRelatableAsync(new RelatableQuery { TaskId = _hero, Text = "hero" }, Ct);
        IReadOnlyList<SearchSuggestion> fromChild = await Api(_mona).FindRelatableAsync(new RelatableQuery { TaskId = child, Text = "sketch" }, Ct);

        Assert.Equal([free], found.Select(task => task.Id));
        Assert.Equal("Spring release", found.Single().Detail);
        Assert.Empty(fromChild);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Api(_omar).FindRelatableAsync(new RelatableQuery { TaskId = 0, Text = "hero" }, Ct));
    }

    [Fact]
    public async Task Finding_a_task_to_relate_with_no_text_lists_tasks_by_name()
    {
        long free = await _mona.QuickAddAsync(_project, "Hero mask");

        IReadOnlyList<SearchSuggestion> found = await Api(_mona).FindRelatableAsync(new RelatableQuery { TaskId = _hero, Text = string.Empty }, Ct);

        Assert.Contains(free, found.Select(task => task.Id));
        Assert.DoesNotContain(_hero, found.Select(task => task.Id));
    }

    private async Task<long> DatedAsync(string name, DateOnly due)
    {
        long task = await _mona.QuickAddAsync(_project, name);
        await _mona.AssignAsync(task, _mona.Id);
        await _mona.Tasks.ChangeDueDateAsync(new ChangeDueDateForm { TaskId = task, DueDate = due }, Ct);
        return task;
    }

    private static FilterCondition Related(FilterOperator filterOperator, params long[] ids) =>
        new() { Field = FilterField.RelatedTo, Operator = filterOperator, Values = ids.Select(id => id.ToString()).ToList() };

    private async Task<long[]> FindAsync(TestWorkspace.Member member, FilterCondition condition) =>
        (await _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct))
        .Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task<RelatedTasksView> Related(TestWorkspace.Member member, long taskId) => (await member.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!;

    private IRelatedTaskService Api(TestWorkspace.Member member) => _workspace.Server.Api<IRelatedTaskService>(member.Browser);

    private Task RelateAsync(TestWorkspace.Member member, (long TaskId, long RelatedId) link) => Api(member).RelateAsync(new RelateTaskForm { TaskId = link.TaskId, RelatedId = link.RelatedId }, Ct);

    private async Task UnrelateAsync(TestWorkspace.Member member, (long TaskId, long RelatedId) link)
    {
        IReadOnlyList<RelatedTaskView> items = (await Related(member, link.TaskId)).Items;
        RelatedTaskView? found = items.FirstOrDefault(item => item.Id == link.RelatedId) ?? items.FirstOrDefault(item => item.IsPrivate);
        await Api(member).UnrelateAsync(new UnrelateTaskForm { TaskId = link.TaskId, LinkId = found?.LinkId ?? 0 }, Ct);
    }

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) => ActivityForAsync(_workspace.Admin, taskId);

    private Task<IReadOnlyList<ActivityView>> ActivityForAsync(TestWorkspace.Member member, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);
}
