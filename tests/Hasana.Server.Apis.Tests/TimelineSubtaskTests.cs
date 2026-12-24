using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

public sealed class TimelineSubtaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _hero;
    private long _sketch;
    private long _ink;

    /// <summary>The hero, due on Thursday, has a dated sketch and an undated ink.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _hero = await DatedAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Hero"), THURSDAY);
        _sketch = await DatedAsync(await SubtaskAsync(_hero, "Sketch"), TUESDAY);
        _ink = await SubtaskAsync(_hero, "Ink");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_parent_counts_its_subtasks_and_shows_them_to_everyone_once_someone_on_the_owning_teams_projects_expands_it()
    {
        ParentTask folded = await ParentAsync(_cast.Omar);
        Assert.Equal((_hero, 2, false, 0), (folded.TaskId, folded.SubtaskCount, folded.IsExpanded, folded.Subtasks.Count));

        await ExpandAsync(_cast.Mona, _hero);

        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _cast.Dina, _cast.Omar })
        {
            ParentTask expanded = await ParentAsync(reader);
            Assert.True(expanded.IsExpanded);
            Assert.Equal([(_sketch, TUESDAY), (_ink, null)], expanded.Subtasks.Select(task => (task.Id, task.DueDate)));
        }

        await SetAsync(_cast.Lina, new ExpandSubtasksForm { TaskId = _hero, IsExpanded = false });

        Assert.False((await ParentAsync(_cast.Omar)).IsExpanded);
    }

    [Fact]
    public async Task Only_those_the_project_says_may_edit_it_expand_or_fold_for_everyone()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gaber Aziz", (_cast.ArtId, TeamRole.Guest));
        List<bool> answers = [];
        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _cast.Dina, _cast.Sami, _cast.Lina, _cast.Omar, guest })
        {
            bool canEdit = (await TimelineAsync(reader)).CanEdit;
            Refusal? refusal = await TestWorkspace.OutcomeAsync(() => ExpandAsync(reader, _hero));
            Assert.Equal(canEdit ? null : Refusal.ProjectChangeNotAllowed, refusal);
            answers.Add(canEdit);
        }

        Assert.Equal([true, true, true, true, false, false], answers);
    }

    [Fact]
    public async Task A_reader_who_may_not_expand_for_everyone_expands_and_folds_on_their_own_screen_alone()
    {
        ProjectQuery own = Query();
        own.ExpandedTaskIds = [_hero];
        Assert.Equal(2, Assert.Single((await _cast.Omar.Projects.GetProjectAsync(own, Ct)).Parents).Subtasks.Count);
        Assert.False((await ParentAsync(_cast.Omar)).IsExpanded);

        await ExpandAsync(_cast.Mona, _hero);
        ProjectQuery folded = Query();
        folded.FoldedTaskIds = [_hero];

        Assert.False(Assert.Single((await _cast.Omar.Projects.GetProjectAsync(folded, Ct)).Parents).IsExpanded);
        Assert.True(Assert.Single((await _cast.Dina.Projects.GetProjectAsync(folded, Ct)).Parents).IsExpanded);
    }

    [Fact]
    public async Task Each_project_that_lists_the_task_keeps_its_own_state()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _hero, ProjectId = other }, Ct);

        await ExpandAsync(_cast.Mona, _hero);

        Assert.True((await ParentAsync(_cast.Mona)).IsExpanded);
        ProjectQuery there = Query();
        there.ProjectId = other;
        Assert.False(Assert.Single((await _cast.Mona.Projects.GetProjectAsync(there, Ct)).Parents).IsExpanded);
    }

    [Fact]
    public async Task Only_a_task_the_project_lists_itself_is_expanded()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        long elsewhere = await _cast.Mona.QuickAddAsync(other, "Elsewhere");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ExpandAsync(_cast.Mona, elsewhere));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ExpandAsync(_cast.Mona, _sketch));
    }

    [Fact]
    public async Task A_project_the_reader_may_not_read_tells_nothing_of_its_parents()
    {
        await ExpandAsync(_cast.Mona, _hero);
        await _cast.Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _cast.ProjectId, Visibility = ItemVisibility.Private }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => TimelineAsync(_cast.Omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => ExpandAsync(_cast.Omar, _hero));
    }

    [Fact]
    public async Task A_subtask_the_project_lists_itself_stays_in_its_own_place_and_is_not_counted_under_its_parent()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _sketch, ProjectId = other }, Ct);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _hero, ProjectId = other }, Ct);
        await _cast.Mona.Projects.ExpandSubtasksAsync(new ExpandSubtasksForm { ProjectId = other, TaskId = _hero, IsExpanded = true }, Ct);
        ProjectQuery there = Query();
        there.ProjectId = other;

        ProjectDetail timeline = await _cast.Mona.Projects.GetProjectAsync(there, Ct);

        ParentTask parent = Assert.Single(timeline.Parents);
        Assert.Equal((1, _ink), (parent.SubtaskCount, Assert.Single(parent.Subtasks).Id));
        Assert.Equal([_sketch, _hero], timeline.Sections[0].Tasks.Select(task => task.Id));
    }

    [Fact]
    public async Task A_parent_that_loses_its_date_keeps_its_subtasks_expanded_and_one_with_none_expands_too()
    {
        await ExpandAsync(_cast.Mona, _hero);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_hero, null), Ct);

        ParentTask undated = await ParentAsync(_cast.Omar);
        Assert.Equal((_hero, 2, true), (undated.TaskId, undated.SubtaskCount, undated.IsExpanded));
        Assert.Equal([(_sketch, TUESDAY), (_ink, null)], undated.Subtasks.Select(task => (task.Id, task.DueDate)));
        Assert.Contains((await TimelineAsync(_cast.Mona)).DateRights, right => right.TaskId == _sketch);

        await SetAsync(_cast.Mona, new ExpandSubtasksForm { TaskId = _hero, IsExpanded = false });
        Assert.False((await ParentAsync(_cast.Omar)).IsExpanded);
        await ExpandAsync(_cast.Mona, _hero);
        Assert.True((await ParentAsync(_cast.Omar)).IsExpanded);
    }

    [Fact]
    public async Task An_expanded_parent_shows_its_subtasks_whatever_the_Filter_says_of_them()
    {
        await ExpandAsync(_cast.Mona, _hero);
        await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Launch");
        ProjectQuery query = Query();
        query.Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["Hero"] }] };

        ProjectDetail timeline = await _cast.Mona.Projects.GetProjectAsync(query, Ct);

        Assert.Equal([_hero], timeline.Sections.SelectMany(section => section.Tasks).Select(task => task.Id));
        Assert.Equal([_sketch, _ink], Assert.Single(timeline.Parents).Subtasks.Select(task => task.Id));
    }

    [Fact]
    public async Task While_only_open_tasks_show_closed_subtasks_are_neither_counted_nor_shown()
    {
        await ExpandAsync(_cast.Mona, _hero);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        ParentTask open = Assert.Single((await OpenOnlyAsync()).Parents);
        Assert.Equal((1, _ink), (open.SubtaskCount, Assert.Single(open.Subtasks).Id));
        Assert.Equal(2, (await ParentAsync(_cast.Mona)).SubtaskCount);

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.Done }, Ct);
        Assert.Empty((await OpenOnlyAsync()).Parents);
    }

    [Fact]
    public async Task Subtasks_come_in_the_order_of_their_parents_own_list()
    {
        long section = await _cast.Mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _hero, Name = "Finish" }, Ct);
        await _cast.Mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = _sketch, SectionId = section }, Ct);
        long polish = await SubtaskAsync(_hero, "Polish");
        await ExpandAsync(_cast.Mona, _hero);

        Assert.Equal([_ink, polish, _sketch], (await ParentAsync(_cast.Mona)).Subtasks.Select(task => task.Id));
    }

    [Fact]
    public async Task A_blocking_subtask_has_its_line_and_its_date_right_only_while_its_parent_is_expanded()
    {
        long launch = await DatedAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Launch"), THURSDAY);
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = launch, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy }, Ct);
        Assert.DoesNotContain((await TimelineAsync(_cast.Mona)).DateRights, right => right.TaskId == _sketch);

        await ExpandAsync(_cast.Mona, _hero);

        ProjectDetail timeline = await TimelineAsync(_cast.Mona);
        Assert.Equal([(_sketch, launch)], timeline.Dependencies.Lines.Select(line => (line.BlockingTaskId, line.BlockedTaskId)));
        Assert.True(timeline.Dependencies.CanLink(_sketch, launch));
        Assert.Equal(new TaskDateRights(_sketch, true, true, "Art"), Assert.Single(timeline.DateRights, right => right.TaskId == _sketch));
        Assert.Empty(timeline.Dependencies.OutsideTasks);
    }

    [Fact]
    public async Task An_expanded_subtask_brings_the_tasks_it_waits_on()
    {
        long other = await _cast.Mona.CreateProjectAsync("Engine", _cast.ArtId);
        long engine = await DatedAsync(await _cast.Mona.QuickAddAsync(other, "Engine upgrade"), TUESDAY);
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = engine, Direction = DependencyDirection.BlockedBy }, Ct);
        Assert.Empty((await TimelineAsync(_cast.Mona)).Dependencies.OutsideTasks);

        await ExpandAsync(_cast.Mona, _hero);

        Assert.Equal([engine], (await TimelineAsync(_cast.Mona)).Dependencies.OutsideTasks.Select(task => task.Id));
    }

    [Fact]
    public async Task Whoever_may_date_an_unscheduled_task_is_told_so_by_the_right_the_change_itself_asks()
    {
        long someday = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Someday");
        await _cast.Mona.AssignAsync(someday, _cast.Mona.Id);
        long beta = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Beta");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = beta, IsMilestone = true }, Ct);
        long done = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Brief");
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        List<bool> answers = [];

        foreach (TestWorkspace.Member reader in new[] { _cast.Omar, huda, _cast.Mona, _cast.Dina })
        {
            IReadOnlyList<TaskDateRights> rights = (await TimelineAsync(reader)).DateRights;
            Assert.DoesNotContain(rights, right => right.TaskId == done);
            foreach (long taskId in new[] { someday, beta })
            {
                TaskDateRights right = Assert.Single(rights, right => right.TaskId == taskId);
                Assert.False(right.CanChangeStart);
                Refusal? refusal = await TestWorkspace.OutcomeAsync(() => reader.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, TUESDAY), Ct));
                Assert.Equal(right.CanChange ? null : Refusal.DueDateNotAllowed, refusal);
                answers.Add(right.CanChange);
                if (right.CanChange)
                    await reader.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, null), Ct);
            }
        }

        Assert.Equal([false, false, false, true, true, true, true, true], answers);
    }

    [Fact]
    public async Task Expanding_reaches_everyone_watching_the_project_once_and_nobody_when_nothing_changes()
    {
        ChangeSignal onProject = new();
        ChangeSignal onTask = new();
        IChangeFeed feed = _cast.Workspace.Server.ChangeFeed(_cast.Omar.Browser);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _cast.ProjectId), onProject.SignalAsync);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _hero), onTask.SignalAsync);

        await ExpandAsync(_cast.Mona, _hero);
        await onProject.WaitAsync();
        await onProject.DrainAsync();
        await onTask.AssertNoneAsync();

        await ExpandAsync(_cast.Mona, _hero);
        await onProject.AssertNoneAsync();
    }

    [Fact]
    public async Task What_changes_an_expanded_subtask_or_its_place_reaches_every_project_that_lists_the_parent()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _hero, ProjectId = other }, Ct);
        long first = await _cast.Mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _hero, Name = "First" }, Ct);
        long second = await _cast.Mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _hero, Name = "Second" }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _cast.Workspace.Server.ChangeFeed(_cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, other), signal.SignalAsync);

        foreach (Func<Task> change in new[]
                 {
                     () => _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_sketch, THURSDAY), Ct),
                     () => _cast.Mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = _ink, SectionId = second }, Ct),
                     () => _cast.Mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _hero, SectionId = second, Places = -1 }, Ct),
                     () => _cast.Mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _hero, SectionId = first }, Ct),
                     () => SubtaskAsync(_hero, "Polish"),
                     () => _cast.Workspace.Server.Api<IDeletionService>(_cast.Lina.Browser).DeleteTaskAsync(_ink, Ct),
                 })
        {
            await signal.DrainAsync();
            await change();
            await signal.WaitAsync();
        }
    }

    [Fact]
    public async Task A_Calendar_names_the_parent_of_a_subtask_the_project_lists_only_to_who_may_read_it_and_leaves_expanded_subtasks_out()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _sketch, ProjectId = other }, Ct);
        await ExpandAsync(_cast.Mona, _hero);
        ProjectQuery query = new() { ProjectId = other, Layout = ViewLayout.Calendar, ShouldReadParentNames = true };
        Assert.Equal((_sketch, "Hero"), await NamedAsync(_cast.Omar));

        await _cast.Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _cast.ProjectId, Visibility = ItemVisibility.Private }, Ct);

        ProjectDetail hidden = await _cast.Omar.Projects.GetProjectAsync(query, Ct);
        Assert.Equal("Sketch", Assert.Single(Assert.Single(hidden.Sections).Tasks).Name);
        Assert.Empty(hidden.ParentNames);
        Assert.Equal((_sketch, "Hero"), await NamedAsync(_cast.Mona));
        query.ProjectId = _cast.ProjectId;
        ProjectDetail own = await _cast.Mona.Projects.GetProjectAsync(query, Ct);
        Assert.Equal("Hero", Assert.Single(Assert.Single(own.Sections).Tasks).Name);
        Assert.Empty(own.Parents);

        async Task<(long, string)> NamedAsync(TestWorkspace.Member reader)
        {
            (long id, string name) = Assert.Single((await reader.Projects.GetProjectAsync(query, Ct)).ParentNames);
            return (id, name);
        }
    }

    [Fact]
    public async Task Renaming_a_task_reaches_the_projects_that_list_a_subtask_of_it()
    {
        long other = await _cast.Mona.CreateProjectAsync("Winter release", _cast.ArtId);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _sketch, ProjectId = other }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _cast.Workspace.Server.ChangeFeed(_cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, other), signal.SignalAsync);

        await _cast.Mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = _hero, Name = "Heroine" }, Ct);

        await signal.WaitAsync();
    }

    private Task ExpandAsync(TestWorkspace.Member person, long taskId) => SetAsync(person, new ExpandSubtasksForm { TaskId = taskId, IsExpanded = true });

    private Task SetAsync(TestWorkspace.Member person, ExpandSubtasksForm form)
    {
        form.ProjectId = _cast.ProjectId;
        return person.Projects.ExpandSubtasksAsync(form, Ct);
    }

    private Task<long> SubtaskAsync(long parentId, string name) => _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private async Task<long> DatedAsync(long taskId, DateOnly due)
    {
        await _cast.Mona.AssignAsync(taskId, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, due), Ct);
        return taskId;
    }

    private ProjectQuery Query() =>
        new() { ProjectId = _cast.ProjectId, Filter = TaskFilter.All, ShouldReadDateRights = true, ShouldReadDependencies = true, ShouldReadSubtasks = true };

    /// <summary>The project as <paramref name="reader" />'s Timeline reads it.</summary>
    private Task<ProjectDetail> TimelineAsync(TestWorkspace.Member reader) => reader.Projects.GetProjectAsync(Query(), Ct);

    /// <summary>The project as Mona's Timeline reads it while it shows only open tasks.</summary>
    private Task<ProjectDetail> OpenOnlyAsync()
    {
        ProjectQuery query = Query();
        query.Filter = TaskFilter.Incomplete;
        return _cast.Mona.Projects.GetProjectAsync(query, Ct);
    }

    private async Task<ParentTask> ParentAsync(TestWorkspace.Member reader) => Assert.Single((await TimelineAsync(reader)).Parents);
}
