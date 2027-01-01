using Hasana.Application.Activity;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class RelatedTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly DUE = new(2026, 12, 28);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace.Member _dana = null!;

    private ArtAndEngineeringCast _cast = null!;
    private long _release;
    private long _hero;

    /// <summary>Mona works on Art's projects, Lina leads Engineering, Dana is in Engineering, Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres), new ArtAndEngineeringCast.Seats(Omar: null));
        _dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.EngineeringId, TeamRole.Member));
        _release = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ship the spring release");
        _hero = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Relating_two_tasks_shows_each_on_the_other_and_in_both_histories_and_changes_nothing_else()
    {
        long cape = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignAsync(_hero, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_hero, DUE), Ct);

        await RelateAsync(_cast.Mona, (_release, _hero));
        await RelateAsync(_cast.Mona, (_release, _hero));
        await RelateAsync(_cast.Mona, (cape, _release));
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _release, Status = WorkStatus.Done }, Ct);

        Assert.Equal([_hero, cape], (await Related(_cast.Mona, _release)).Items.Select(item => item.Id!.Value).Order());
        Assert.Equal([_release], (await Related(_cast.Mona, _hero)).Items.Select(item => item.Id!.Value));
        TaskDetail hero = await _cast.Mona.Tasks.GetTaskAsync(_hero, Ct);
        Assert.Equal((WorkStatus.ToDo, DUE, 0), (hero.Status, hero.DueDate, hero.PushCount));
        Assert.Equal([ActivityKind.RelatedTaskAdded], (await ActivityAsync(_hero)).Where(entry => entry.Kind == ActivityKind.RelatedTaskAdded).Select(entry => entry.Kind));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Ship the spring release" });
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Sketch the hero" });

        await UnrelateAsync(_cast.Mona, (_hero, _release));
        await UnrelateAsync(_cast.Mona, (_hero, _release));

        Assert.Equal([cape], (await Related(_cast.Mona, _release)).Items.Select(item => item.Id!.Value));
        Assert.Empty((await Related(_cast.Mona, _hero)).Items);
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskRemoved, To: "Ship the spring release" });
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskRemoved, To: "Sketch the hero" });
    }

    [Fact]
    public async Task A_related_task_carries_both_its_dates_and_whether_it_is_late()
    {
        await _cast.Mona.AssignAsync(_hero, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_hero, DUE), Ct);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_hero, DUE.AddDays(-3)), Ct);
        await RelateAsync(_cast.Mona, (_release, _hero));

        RelatedTaskView onTime = Assert.Single((await Related(_cast.Mona, _release)).Items);
        _cast.Workspace.Server.Clock.Advance(DUE.AddDays(2).ToDateTime(TimeOnly.MinValue) - _cast.Workspace.Server.Clock.GetUtcNow().UtcDateTime);
        RelatedTaskView late = Assert.Single((await Related(_cast.Mona, _release)).Items);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _hero, Status = WorkStatus.Done }, Ct);
        RelatedTaskView done = Assert.Single((await Related(_cast.Mona, _release)).Items);

        Assert.Equal((DUE.AddDays(-3), DUE, false), (onTime.StartDate, onTime.DueDate, onTime.IsLate));
        Assert.Equal((true, false), (late.IsLate, done.IsLate));
    }

    [Fact]
    public async Task Anyone_who_may_change_either_task_and_read_the_other_relates_them_across_teams_and_projects()
    {
        long engineeringProject = await _cast.Lina.CreateProjectAsync("Platform", _cast.EngineeringId);
        long platform = await _cast.Lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");
        long secretProject = await _cast.Lina.CreateProjectAsync("Reorganisation", (_cast.EngineeringId, ItemVisibility.Private));
        long secret = await _cast.Lina.QuickAddAsync(secretProject, "Merge teams");

        await RelateAsync(_cast.Mona, (_hero, platform));
        await RelateAsync(_cast.Lina, (platform, _release));

        Assert.Equal([_release, _hero], (await Related(_cast.Mona, platform)).Items.Select(item => item.Id!.Value).Order());
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => RelateAsync(_cast.Omar, (_hero, _release)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_cast.Mona, (_hero, secret)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_cast.Omar, (secret, _hero)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RelateAsync(_cast.Mona, (_hero, 0)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => UnrelateAsync(_cast.Omar, (_hero, platform)));
        Assert.Equal([_release, _hero], (await Related(_cast.Mona, platform)).Items.Select(item => item.Id!.Value).Order());
    }

    [Fact]
    public async Task A_task_is_never_related_to_itself_its_parent_or_its_subtasks_at_any_depth()
    {
        long child = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long grandchild = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);

        foreach ((long task, long other) in new[] { (_hero, _hero), (_hero, child), (child, _hero), (_hero, grandchild), (grandchild, _hero), (child, grandchild) })
            await TestWorkspace.AssertRefusedAsync(Refusal.RelatedToOwnSubtask, () => RelateAsync(_cast.Mona, (task, other)));

        await RelateAsync(_cast.Mona, (child, _release));
        Assert.Empty((await Related(_cast.Mona, _hero)).Items);
    }

    [Fact]
    public async Task A_task_has_at_most_a_hundred_related_tasks_whichever_side_asks()
    {
        List<long> many = [];
        for (int index = 0; index < RelatedTask.MAX_PER_TASK; index++)
            many.Add(await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Part {index}"));

        foreach (long part in many)
            await RelateAsync(_cast.Mona, (_release, part));

        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedLimitReached, () => RelateAsync(_cast.Mona, (_release, _hero)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedLimitReached, () => RelateAsync(_cast.Mona, (_hero, _release)));
        await RelateAsync(_cast.Mona, (_release, many[0]));
        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_cast.Mona, _release)).Items.Count);

        await UnrelateAsync(_cast.Mona, (_release, many[0]));
        await RelateAsync(_cast.Mona, (_hero, _release));
        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_cast.Mona, _release)).Items.Count);
    }

    [Fact]
    public async Task Related_tasks_list_open_ones_by_due_date_then_undated_then_completed_newest_first_then_private_and_count_only_readable_ones()
    {
        long soon = await DatedAsync("Soon", DUE);
        long later = await DatedAsync("Later", DUE.AddDays(7));
        long undated = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Undated");
        long first = await DatedAsync("Finished first", DUE);
        long second = await DatedAsync("Finished second", DUE);
        long secretProject = await _cast.Lina.CreateProjectAsync("Reorganisation", (_cast.EngineeringId, ItemVisibility.Private));
        long secret = await _cast.Lina.QuickAddAsync(secretProject, "Merge teams");
        foreach (long task in new[] { later, first, undated, secret, second, soon })
            await RelateAsync(task == secret ? _cast.Lina : _cast.Mona, (_release, task));

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = first, Status = WorkStatus.Done }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = second, Status = WorkStatus.Done }, Ct);

        RelatedTasksView seen = await Related(_cast.Mona, _release);
        Assert.Equal([soon, later, undated, second, first], seen.Items.Take(5).Select(item => item.Id!.Value));
        Assert.Equal((null, true, null, 2, 5), (seen.Items[5].Name, seen.Items[5].IsPrivate, seen.Items[5].Id, seen.CompletedCount, seen.ReadableCount));
        RelatedTasksView outsider = await Related(_cast.Omar, _release);
        Assert.Equal((2, 5, null), (outsider.CompletedCount, outsider.ReadableCount, outsider.Items[5].Id));
        RelatedTasksView engineer = await Related(_cast.Lina, _release);
        Assert.Equal(("Merge teams", 2, 6), (engineer.Items.Single(item => item.Id == secret).Name, engineer.CompletedCount, engineer.ReadableCount));
    }

    [Fact]
    public async Task A_related_task_the_reader_may_not_read_shows_as_private_with_nothing_else_unless_they_may_change_the_task()
    {
        long secretProject = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long secret = await _cast.Mona.QuickAddAsync(secretProject, "Merge teams");
        await RelateAsync(_cast.Mona, (secret, _hero));

        RelatedTaskView hidden = Assert.Single((await Related(_cast.Omar, _hero)).Items);
        Assert.Equal((null, null, null, true), (hidden.Id, hidden.Name, hidden.Status, hidden.IsPrivate));
        Assert.Equal((0, 0), ((await Related(_cast.Omar, _hero)).CompletedCount, (await Related(_cast.Omar, _hero)).ReadableCount));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Merge teams" });
        Assert.Contains(await ActivityForAsync(_cast.Omar, _hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: null });

        await _cast.Mona.AssignTeamAsync(_hero, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(_hero, _dana.Id);
        RelatedTaskView forAssignee = Assert.Single((await Related(_dana, _hero)).Items);
        Assert.Equal((null, null, true, true), (forAssignee.Id, forAssignee.Name, forAssignee.IsPrivate, forAssignee.CanRemove));

        await UnrelateAsync(_dana, (_hero, secret));

        Assert.Empty((await Related(_dana, _hero)).Items);
    }

    [Fact]
    public async Task Neither_the_order_nor_the_link_ids_of_private_related_tasks_tell_which_is_older()
    {
        long secretProject = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        List<long> secrets = [];
        for (int index = 0; index < 12; index++)
            secrets.Add(await _cast.Mona.QuickAddAsync(secretProject, $"Merge team {index}"));

        await _cast.Mona.DescribeAsync(_hero, string.Join(' ', secrets.Select(id => $"[task](hasana:task/{id})")));

        Dictionary<long, long> tasksByLink = (await Related(_cast.Mona, _hero)).Items.ToDictionary(item => item.LinkId, item => item.Id!.Value);
        List<long> links = (await Related(_cast.Omar, _hero)).Items.Select(item => item.LinkId).ToList();
        List<long> listed = links.Select(link => tasksByLink[link]).ToList();
        List<long> byLink = links.Order().Select(link => tasksByLink[link]).ToList();
        Assert.Equal(secrets, listed.Order());
        Assert.NotEqual(secrets, listed);
        Assert.NotEqual(secrets, listed.AsEnumerable().Reverse());
        Assert.NotEqual(secrets, byLink);
        Assert.NotEqual(secrets, byLink.AsEnumerable().Reverse());
        Assert.Equal(links, (await Related(_cast.Omar, _hero)).Items.Select(item => item.LinkId));
    }

    [Fact]
    public async Task Deleting_either_task_removes_the_link_for_good_and_a_restore_does_not_bring_it_back()
    {
        long child = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        await RelateAsync(_cast.Mona, (_hero, _release));
        await RelateAsync(_cast.Mona, (child, _release));
        IDeletionService deletion = _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser);

        await deletion.DeleteTaskAsync(_hero, Ct);

        Assert.Empty((await Related(_cast.Mona, _release)).Items);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _hero }, Ct);
        Assert.Empty((await Related(_cast.Mona, _release)).Items);
        Assert.Empty((await Related(_cast.Mona, _hero)).Items);
        Assert.Empty((await Related(_cast.Mona, child)).Items);
    }

    [Fact]
    public async Task Deleting_a_project_removes_the_links_of_its_tasks()
    {
        long elsewhere = await _cast.Lina.CreateProjectAsync("Platform", _cast.EngineeringId);
        long platform = await _cast.Lina.QuickAddAsync(elsewhere, "Upgrade the renderer");
        await RelateAsync(_cast.Lina, (platform, _hero));

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).DeleteProjectAsync(_cast.ProjectId, Ct);

        Assert.Empty((await Related(_cast.Lina, platform)).Items);
    }

    [Fact]
    public async Task Merging_a_duplicate_moves_its_links_to_the_original_and_drops_those_that_cannot_be_kept()
    {
        long duplicate = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Draw the hero");
        await _cast.Mona.AssignTeamAsync(duplicate, _cast.EngineeringId);
        long child = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long already = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        foreach (long other in new[] { _release, child, already, _hero })
            await RelateAsync(_cast.Mona, (duplicate, other));

        await RelateAsync(_cast.Mona, (_hero, already));

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        Assert.Empty((await Related(_cast.Mona, duplicate)).Items);
        Assert.Equal([_release, already], (await Related(_cast.Mona, _hero)).Items.Select(item => item.Id!.Value).Order());
        Assert.Equal([_hero], (await Related(_cast.Mona, _release)).Items.Select(item => item.Id!.Value));
        Assert.Empty((await Related(_cast.Mona, child)).Items);
        Assert.Contains(await ActivityAsync(_release), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Sketch the hero" });
    }

    [Fact]
    public async Task A_reader_may_take_off_a_link_when_they_may_change_either_task_and_read_the_other()
    {
        long engineeringProject = await _cast.Lina.CreateProjectAsync("Platform", _cast.EngineeringId);
        long platform = await _cast.Lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");
        await RelateAsync(_cast.Mona, (_hero, platform));
        await RelateAsync(_cast.Mona, (_hero, _release));

        RelatedTasksView seen = await Related(_cast.Lina, _hero);

        Assert.Equal([(platform, true), (_release, false)], seen.Items.OrderBy(item => item.Id == platform ? 0 : 1).Select(item => (item.Id!.Value, item.CanRemove)));
        Assert.DoesNotContain(true, (await Related(_cast.Omar, _hero)).Items.Select(item => item.CanRemove));
        await TestWorkspace.AssertRefusedAsync(Refusal.RelatedTaskChangeNotAllowed, () => UnrelateAsync(_cast.Lina, (_hero, _release)));

        await UnrelateAsync(_cast.Lina, (_hero, platform));

        Assert.Equal([_release], (await Related(_cast.Mona, _hero)).Items.Select(item => item.Id!.Value));
    }

    [Fact]
    public async Task Merging_a_duplicate_reaches_the_pages_of_the_tasks_it_moves_links_between()
    {
        long duplicate = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Draw the hero");
        await _cast.Mona.AssignTeamAsync(duplicate, _cast.EngineeringId);
        await RelateAsync(_cast.Mona, (duplicate, _release));
        LiveItem releasePage = new(LiveItemKind.Task, _release);
        await _cast.Workspace.Server.Changes.WaitForAsync(items => items.Contains(releasePage), Ct);
        int before = _cast.Workspace.Server.Changes.Items.Count(item => item == releasePage);

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        await _cast.Workspace.Server.Changes.WaitForAsync(items => items.Count(item => item == releasePage) > before, Ct);
    }

    [Fact]
    public async Task Merging_a_duplicate_keeps_at_most_a_hundred_links_on_the_original()
    {
        long duplicate = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Draw the hero");
        await _cast.Mona.AssignTeamAsync(duplicate, _cast.EngineeringId);
        for (int index = 0; index < 60; index++)
        {
            await RelateAsync(_cast.Mona, (duplicate, await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Duplicate part {index}")));
            await RelateAsync(_cast.Mona, (_hero, await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Original part {index}")));
        }

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _hero }, Ct);

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await Related(_cast.Mona, _hero)).Items.Count);
        Assert.Empty((await Related(_cast.Mona, duplicate)).Items);
    }

    [Fact]
    public async Task Suggesting_tasks_for_the_related_operator_lists_tasks_by_name_when_nothing_is_typed()
    {
        IReadOnlyList<SearchSuggestion> found = await _cast.Workspace.Server.Api<ISearchService>(_cast.Mona.Browser).SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related }, Ct);

        Assert.Equal(["Ship the spring release", "Sketch the hero"], found.Select(task => task.Name).Order());
    }

    [Fact]
    public async Task Related_to_is_a_filter_condition_that_finds_tasks_anywhere_and_names_only_what_the_reader_may_read()
    {
        long cape = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        long lone = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Lone task");
        long secretProject = await _cast.Lina.CreateProjectAsync("Reorganisation", (_cast.EngineeringId, ItemVisibility.Private));
        long secret = await _cast.Lina.QuickAddAsync(secretProject, "Merge teams");
        await RelateAsync(_cast.Mona, (_release, _hero));
        await RelateAsync(_cast.Mona, (_release, cape));
        await RelateAsync(_cast.Lina, (secret, lone));

        Assert.Equal([_hero, cape], await FindAsync(_cast.Mona, Related(FilterOperator.Is, _release)));
        Assert.Equal([_release], await FindAsync(_cast.Mona, Related(FilterOperator.Is, _hero, cape)));
        Assert.Equal([_release, _hero, cape], await FindAsync(_cast.Mona, RelatedToAny()));
        Assert.Equal(await FindAsync(_cast.Omar, Related(FilterOperator.Is, TestWorkspace.UNKNOWN_ID)), await FindAsync(_cast.Omar, Related(FilterOperator.Is, secret)));
        Assert.Contains(lone, await FindAsync(_cast.Lina, RelatedToAny()));
        Assert.DoesNotContain(lone, await FindAsync(_cast.Omar, RelatedToAny()));

        ISearchService search = _cast.Workspace.Server.Api<ISearchService>(_cast.Omar.Browser);
        Assert.Equal(["Rig the cape"], (await search.SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = "cape" }, Ct)).Select(found => found.Name));
        Assert.Empty(await search.SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = "merge" }, Ct));
        SearchNames names = await search.NameAsync(new SearchNameForm { Where = new FilterGroup { Conditions = [Related(FilterOperator.Is, cape, secret)] } }, Ct);
        Assert.Equal(("Rig the cape", null), (names.NameOf(FilterValueType.Task, cape), names.NameOf(FilterValueType.Task, secret)));
    }

    [Fact]
    public async Task A_filter_of_one_project_may_name_a_related_task_of_another()
    {
        long elsewhere = await _cast.Mona.CreateProjectAsync("Posters", _cast.ArtId);
        long poster = await _cast.Mona.QuickAddAsync(elsewhere, "Print the poster");
        await RelateAsync(_cast.Mona, (poster, _hero));
        FilterGroup where = new() { Conditions = [Related(FilterOperator.Is, poster)] };

        ProjectDetail shown = await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Where = where }, Ct);
        FilterGroup? marked = await _cast.Workspace.Server.Api<ITaskFilterService>(_cast.Mona.Browser).MarkUnavailableAsync(where, _cast.ProjectId, Ct);

        Assert.Equal([_hero], shown.Sections.SelectMany(section => section.Tasks).Select(task => task.Id));
        Assert.False(marked!.Conditions.Single().IsUnavailable);
    }

    [Fact]
    public async Task Finding_a_task_to_relate_leaves_out_itself_its_parent_and_subtasks_and_those_already_related()
    {
        long child = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Hero colours" }, Ct);
        long related = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Hero cape");
        long free = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Hero mask");
        long secretProject = await _cast.Lina.CreateProjectAsync("Reorganisation", (_cast.EngineeringId, ItemVisibility.Private));
        await _cast.Lina.QuickAddAsync(secretProject, "Hero secret");
        await RelateAsync(_cast.Mona, (_hero, related));

        IReadOnlyList<SearchSuggestion> found = await Api(_cast.Mona).FindRelatableAsync(new RelatableQuery { TaskId = _hero, Text = "hero" }, Ct);
        IReadOnlyList<SearchSuggestion> fromChild = await Api(_cast.Mona).FindRelatableAsync(new RelatableQuery { TaskId = child, Text = "sketch" }, Ct);

        Assert.Equal([free], found.Select(task => task.Id));
        Assert.Equal("Spring release", found.Single().Detail);
        Assert.Empty(fromChild);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Api(_cast.Omar).FindRelatableAsync(new RelatableQuery { TaskId = 0, Text = "hero" }, Ct));
    }

    [Fact]
    public async Task Finding_a_task_to_relate_with_no_text_lists_tasks_by_name()
    {
        long free = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Hero mask");

        IReadOnlyList<SearchSuggestion> found = await Api(_cast.Mona).FindRelatableAsync(new RelatableQuery { TaskId = _hero, Text = string.Empty }, Ct);

        Assert.Contains(free, found.Select(task => task.Id));
        Assert.DoesNotContain(_hero, found.Select(task => task.Id));
    }

    private async Task<long> DatedAsync(string name, DateOnly due)
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, name);
        await _cast.Mona.AssignAsync(task, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, due), Ct);
        return task;
    }

    private static FilterCondition RelatedToAny() => new() { Field = FilterField.RelatedTo, Operator = FilterOperator.IsNot, HasNone = true };

    private static FilterCondition Related(FilterOperator filterOperator, params long[] ids) =>
        new() { Field = FilterField.RelatedTo, Operator = filterOperator, Values = ids.Select(id => id.ToString()).ToList() };

    private async Task<long[]> FindAsync(TestWorkspace.Member member, FilterCondition condition) =>
        (await _cast.Workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct))
        .Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task<RelatedTasksView> Related(TestWorkspace.Member member, long taskId) => (await member.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!;

    private IRelatedTaskService Api(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IRelatedTaskService>(member.Browser);

    private Task RelateAsync(TestWorkspace.Member member, (long TaskId, long RelatedId) link) => Api(member).RelateAsync(new RelateTaskForm { TaskId = link.TaskId, RelatedId = link.RelatedId }, Ct);

    private async Task UnrelateAsync(TestWorkspace.Member member, (long TaskId, long RelatedId) link)
    {
        IReadOnlyList<RelatedTaskView> items = (await Related(member, link.TaskId)).Items;
        RelatedTaskView? found = items.FirstOrDefault(item => item.Id == link.RelatedId) ?? items.FirstOrDefault(item => item.IsPrivate);
        await Api(member).UnrelateAsync(new UnrelateTaskForm { TaskId = link.TaskId, LinkId = found?.LinkId ?? 0 }, Ct);
    }

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) => ActivityForAsync(_cast.Workspace.Admin, taskId);

    private Task<IReadOnlyList<ActivityView>> ActivityForAsync(TestWorkspace.Member member, long taskId) =>
        _cast.Workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);
}
