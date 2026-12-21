using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class TaskHomeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _backlog;
    private long _delivery;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (engineering, TeamRole.Member));
        _backlog = await _mona.CreateBacklogAsync("Ideas", art);
        _delivery = await _huda.CreateProjectAsync("Spring release", engineering);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Backlog_task_joins_a_Delivery_project_and_shows_in_both()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");

        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        ProjectDetail delivery = await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct);
        ProjectDetail backlog = await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog }, Ct);
        Assert.Equal(["Sketch the hero"], delivery.Sections.SelectMany(section => section.Tasks).Select(row => row.Name));
        Assert.Equal(["Sketch the hero"], backlog.Sections.SelectMany(section => section.Tasks).Select(row => row.Name));
        TaskDetail detail = await _huda.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(["Ideas", "Spring release"], detail.Homes.Select(home => home.ProjectName));
    }

    [Fact]
    public async Task A_task_joins_a_section_of_the_other_project_after_its_last_task_and_adding_it_again_changes_nothing()
    {
        long review = await _huda.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _delivery, Name = "Review" }, Ct);
        await _huda.QuickAddAsync(new QuickAddForm { ProjectId = _delivery, SectionId = review, Name = "Ship the build" });
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        AddHomeForm form = new() { TaskId = task, ProjectId = _delivery, SectionId = review };

        await _huda.Homes.AddHomeAsync(form, Ct);
        await _huda.Homes.AddHomeAsync(form, Ct);

        ProjectDetail delivery = await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct);
        Assert.Equal(["Ship the build", "Sketch the hero"], delivery.Sections.Single(section => section.Id == review).Tasks.Select(row => row.Name));
        Assert.Equal((_delivery, "Spring release", (long?)review, "Review"),
            (await _huda.Tasks.GetTaskAsync(task, Ct)).Homes.Where(home => home.ProjectId == _delivery).Select(home => (home.ProjectId, home.ProjectName, home.SectionId, home.SectionName)).Single());
    }

    [Fact]
    public async Task Adding_a_task_is_refused_for_someone_who_does_not_work_on_the_projects_team_and_for_an_unknown_task_project_or_section()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        long sectionOfBacklog = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _backlog, Name = "Ideas" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = TestWorkspace.UNKNOWN_ID, ProjectId = _delivery }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery, SectionId = sectionOfBacklog }, Ct));
    }

    [Fact]
    public async Task Whoever_works_on_the_projects_of_some_team_may_add_a_task_they_cannot_edit_to_a_project()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        TaskDetail seenByHuda = await _huda.Tasks.GetTaskAsync(task, Ct);
        TaskDetail seenByOmar = await omar.Tasks.GetTaskAsync(task, Ct);

        Assert.Equal((false, true), (seenByHuda.CanEdit, seenByHuda.CanAddToProject));
        Assert.Equal((false, false), (seenByOmar.CanEdit, seenByOmar.CanAddToProject));
    }

    [Fact]
    public async Task A_subtask_at_any_depth_inherits_its_parents_projects_and_can_be_added_to_others_and_taken_out_again()
    {
        (_, long child, long grandchild) = await AddFamilyAsync();
        Assert.Equal([(_backlog, true)], await HomesOf(_mona, grandchild));

        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = child, ProjectId = _delivery }, Ct);

        Assert.Equal([(_backlog, true), (_delivery, false)], await HomesOf(_mona, child));
        Assert.Equal([(_backlog, true), (_delivery, true)], await HomesOf(_mona, grandchild));
        Assert.Equal(["Thumbnails"], await RowsOf(_delivery));
        Assert.Equal(["Sketch the hero"], await RowsOf(_backlog));
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = grandchild, ProjectId = _delivery }, Ct);
        Assert.Equal(["Thumbnails"], await RowsOf(_delivery));
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskNotInProject, () => RemoveAsync(_huda, (grandchild, _delivery)));
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskNotInProject, () => RemoveAsync(_mona, (child, _backlog)));

        await RemoveAsync(_huda, (child, _delivery));

        Assert.Equal([(_backlog, true)], await HomesOf(_mona, child));
        Assert.Empty(await RowsOf(_delivery));
    }

    [Fact]
    public async Task A_subtask_added_to_a_project_moves_among_its_sections()
    {
        (_, long child, _) = await AddFamilyAsync();
        long review = await _huda.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _delivery, Name = "Review" }, Ct);
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = child, ProjectId = _delivery }, Ct);

        await _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = child, ProjectId = _delivery, SectionId = review }, Ct);

        TaskHomeView home = (await _huda.Tasks.GetTaskAsync(child, Ct)).Homes.Single(item => item.ProjectId == _delivery);
        Assert.Equal(("Review", false), (home.SectionName, home.IsInherited));
    }

    [Fact]
    public async Task Handing_a_task_over_hands_over_its_subtasks_at_any_depth_but_not_by_taking_a_subtask_out()
    {
        (long task, long child, long grandchild) = await AddFamilyAsync();
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = child, ProjectId = _delivery }, Ct);
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        await RemoveAsync(_mona, (task, _backlog));

        foreach (long id in new[] { task, child, grandchild })
        {
            TaskDetail detail = await _huda.Tasks.GetTaskAsync(id, Ct);
            Assert.Equal((_delivery, true), (detail.ProjectId, detail.CanEdit));
            Assert.False((await _mona.Tasks.GetTaskAsync(id, Ct)).CanEdit);
        }

        await RemoveAsync(_huda, (child, _delivery));

        Assert.Equal(_delivery, (await _huda.Tasks.GetTaskAsync(child, Ct)).ProjectId);
        Assert.Equal([(_delivery, true)], await HomesOf(_huda, child));
    }

    [Fact]
    public async Task Adding_a_private_subtask_to_a_public_project_opens_it_and_what_is_under_it_but_not_what_is_above()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ItemVisibility.Private));
        long task = await _huda.QuickAddAsync(secret, "Plan the reorg");
        long child = await _huda.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "List the teams" }, Ct);
        long grandchild = await _huda.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Ask the leads" }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => omar.Tasks.GetTaskAsync(grandchild, Ct));

        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = child, ProjectId = _delivery }, Ct);

        Assert.Equal([(_delivery, false)], await HomesOf(omar, child));
        Assert.Equal([(_delivery, true)], await HomesOf(omar, grandchild));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => omar.Tasks.GetTaskAsync(task, Ct));
    }

    [Fact]
    public async Task A_private_task_is_read_by_the_people_who_read_the_other_project_it_lives_in()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ItemVisibility.Private));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long task = await _huda.QuickAddAsync(secret, "Plan the reorg");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => omar.Tasks.GetTaskAsync(task, Ct));

        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        Assert.Equal("Plan the reorg", (await omar.Tasks.GetTaskAsync(task, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct));
    }

    [Fact]
    public async Task The_subtasks_of_a_private_task_are_read_by_the_people_who_read_the_other_project_it_lives_in()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ItemVisibility.Private));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long task = await _huda.QuickAddAsync(secret, "Plan the reorg");
        long subtask = await _huda.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "List the teams" }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => omar.Tasks.GetTaskAsync(subtask, Ct));

        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        Assert.Equal("List the teams", (await omar.Tasks.GetTaskAsync(subtask, Ct)).Name);
    }

    [Fact]
    public async Task A_reader_of_a_task_sees_only_the_projects_it_lives_in_that_they_may_read()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ItemVisibility.Private));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long task = await _huda.QuickAddAsync(secret, "Plan the reorg");
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        Assert.Equal(["Spring release"], (await omar.Tasks.GetTaskAsync(task, Ct)).Homes.Select(home => home.ProjectName));
        Assert.Equal(["Reorg", "Spring release"], (await _huda.Tasks.GetTaskAsync(task, Ct)).Homes.Select(home => home.ProjectName));
    }

    [Fact]
    public async Task A_reader_of_a_task_through_another_project_is_not_sent_the_name_of_an_owning_project_that_is_private_to_them()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ItemVisibility.Private));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long task = await _huda.QuickAddAsync(secret, "Plan the reorg");
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        TaskDetail seenByOmar = await omar.Tasks.GetTaskAsync(task, Ct);
        TaskDetail seenByHuda = await _huda.Tasks.GetTaskAsync(task, Ct);

        Assert.Null(seenByOmar.ProjectName);
        Assert.Equal(secret, seenByOmar.ProjectId);
        Assert.Equal("Reorg", seenByHuda.ProjectName);
        Assert.False(seenByOmar.CanEdit);
    }

    [Fact]
    public async Task A_task_leaves_a_project_but_never_its_last_one_and_the_next_project_takes_over_the_ownership()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        await _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery }, Ct);

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _backlog }, Ct);

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal([_delivery], detail.Homes.Select(home => home.ProjectId));
        Assert.Equal((_delivery, true), (detail.ProjectId, detail.CanEdit));
        Assert.False((await _mona.Tasks.GetTaskAsync(task, Ct)).CanEdit);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskNeedsAHome, () => _huda.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _delivery }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskNotInProject, () => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _backlog }, Ct));
        Assert.Empty((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog }, Ct)).Sections.SelectMany(section => section.Tasks));
    }

    [Fact]
    public async Task A_task_moves_to_a_place_in_another_section_and_within_its_section()
    {
        long doing = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _backlog, Name = "Doing" }, Ct);
        long sketch = await _mona.QuickAddAsync(_backlog, "Sketch");
        await _mona.QuickAddAsync(_backlog, "Ink");
        long colour = await _mona.QuickAddAsync(_backlog, "Colour");
        await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _backlog, SectionId = doing, Name = "Polish" });

        long polish = await IdOfAsync("Polish");
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = sketch, ProjectId = _backlog, SectionId = doing, NeighbourId = polish }, Ct);
        await AssertColumnsAsync(doing, (["Ink", "Colour"], ["Sketch", "Polish"]));

        long ink = await IdOfAsync("Ink");
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = colour, ProjectId = _backlog, NeighbourId = ink }, Ct);
        await AssertColumnsAsync(doing, (["Colour", "Ink"], ["Sketch", "Polish"]));

        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = sketch, ProjectId = _backlog, SectionId = doing, NeighbourId = polish, IsAfterNeighbour = true }, Ct);
        await AssertColumnsAsync(doing, (["Colour", "Ink"], ["Polish", "Sketch"]));
    }

    [Fact]
    public async Task Moving_a_task_is_refused_for_a_project_it_does_not_live_in_or_a_section_of_another_project_or_someone_who_cannot_change_the_project()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        long deliverySection = await _huda.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _delivery, Name = "Review" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TaskNotInProject, () => _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _delivery }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _backlog, SectionId = deliverySection }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _backlog }, Ct));
    }

    [Theory]
    [InlineData(TaskFilter.Incomplete)]
    [InlineData(TaskFilter.OpenAndRecentlyClosed)]
    [InlineData(TaskFilter.CompletedOnly)]
    public async Task A_task_takes_its_place_beside_a_visible_neighbour_among_the_tasks_the_completion_filter_hides(TaskFilter filter)
    {
        (long section, long loose, long first, long second) = await ArrangeHiddenAroundVisibleAsync(filter);
        Assert.Equal(["Visible 1", "Visible 2"], await SectionNamesAsync(section, filter));

        await MoveAsync(new MoveTaskForm { TaskId = loose, ProjectId = _backlog, SectionId = section, NeighbourId = second });
        Assert.Equal(["Hidden 1", "Visible 1", "Hidden 2", "Loose", "Visible 2", "Hidden 3"], await SectionNamesAsync(section, TaskFilter.All));

        await MoveAsync(new MoveTaskForm { TaskId = loose, ProjectId = _backlog, SectionId = section, NeighbourId = second, IsAfterNeighbour = true });
        Assert.Equal(["Hidden 1", "Visible 1", "Hidden 2", "Visible 2", "Loose", "Hidden 3"], await SectionNamesAsync(section, TaskFilter.All));

        await MoveAsync(new MoveTaskForm { TaskId = loose, ProjectId = _backlog, SectionId = section, NeighbourId = first });
        Assert.Equal(["Hidden 1", "Loose", "Visible 1", "Hidden 2", "Visible 2", "Hidden 3"], await SectionNamesAsync(section, TaskFilter.All));
    }

    [Theory]
    [InlineData(TaskFilter.Incomplete)]
    [InlineData(TaskFilter.OpenAndRecentlyClosed)]
    [InlineData(TaskFilter.CompletedOnly)]
    public async Task With_no_neighbour_a_task_goes_last_in_a_section_whose_tasks_are_all_hidden_and_keeps_its_place_in_its_own(TaskFilter filter)
    {
        (long section, long loose, long first, _) = await ArrangeHiddenAroundVisibleAsync(filter);
        long hidden = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _backlog, Name = "Hidden only" }, Ct);
        foreach (string name in new[] { "Hidden 1", "Hidden 2", "Hidden 3" })
            await MoveAsync(new MoveTaskForm { TaskId = await IdOfAsync(name), ProjectId = _backlog, SectionId = hidden });
        Assert.Empty(await SectionNamesAsync(hidden, filter));

        await MoveAsync(new MoveTaskForm { TaskId = loose, ProjectId = _backlog, SectionId = hidden });
        await MoveAsync(new MoveTaskForm { TaskId = first, ProjectId = _backlog, SectionId = section });

        Assert.Equal(["Hidden 1", "Hidden 2", "Hidden 3", "Loose"], await SectionNamesAsync(hidden, TaskFilter.All));
        Assert.Equal(["Visible 1", "Visible 2"], await SectionNamesAsync(section, TaskFilter.All));
    }

    [Fact]
    public async Task A_neighbour_that_is_not_another_task_of_the_target_section_is_refused()
    {
        long doing = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _backlog, Name = "Doing" }, Ct);
        long task = await _mona.QuickAddAsync(_backlog, "Sketch");
        long elsewhere = await _mona.QuickAddAsync(_backlog, "Ink");
        long foreign = await _huda.QuickAddAsync(_delivery, "Ship the build");

        foreach (long neighbour in new[] { task, elsewhere, foreign, TestWorkspace.UNKNOWN_ID })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.NeighbourNotInSection,
                () => MoveAsync(new MoveTaskForm { TaskId = task, ProjectId = _backlog, SectionId = doing, NeighbourId = neighbour }));
        }

        await AssertColumnsAsync(doing, (["Sketch", "Ink"], []));
    }

    /// <summary>A section holding Hidden 1, Visible 1, Hidden 2, Visible 2 and Hidden 3 under <paramref name="filter" />, and a task Loose outside it.</summary>
    private async Task<(long Section, long Loose, long First, long Second)> ArrangeHiddenAroundVisibleAsync(TaskFilter filter)
    {
        long section = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _backlog, Name = "Doing" }, Ct);
        Dictionary<string, long> ids = new();
        foreach (string name in new[] { "Hidden 1", "Visible 1", "Hidden 2", "Visible 2", "Hidden 3" })
            ids[name] = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _backlog, SectionId = section, Name = name });

        long loose = await _mona.QuickAddAsync(_backlog, "Loose");
        bool isCompletedShown = filter == TaskFilter.CompletedOnly;
        foreach ((string name, long id) in ids)
        {
            if (name.StartsWith("Hidden", StringComparison.Ordinal) != isCompletedShown)
                await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = WorkStatus.Done }, Ct);
        }

        if (filter == TaskFilter.OpenAndRecentlyClosed)
            _workspace.Server.Clock.Advance(TimeSpan.FromDays(20));

        return (section, loose, ids["Visible 1"], ids["Visible 2"]);
    }

    private Task MoveAsync(MoveTaskForm form) => _mona.Homes.MoveTaskAsync(form, Ct);

    private async Task<string[]> SectionNamesAsync(long sectionId, TaskFilter filter)
    {
        ProjectDetail view = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog, Filter = filter }, Ct);
        return view.Sections.Single(item => item.Id == sectionId).Tasks.Select(row => row.Name).ToArray();
    }

    private async Task<long> IdOfAsync(string name)
    {
        ProjectDetail view = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog, Filter = TaskFilter.All }, Ct);
        return view.Sections.SelectMany(section => section.Tasks).Single(row => row.Name == name).Id;
    }

    private async Task AssertColumnsAsync(long section, (string[] NoSection, string[] Doing) expected)
    {
        ProjectDetail view = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog }, Ct);
        Assert.Equal(expected.NoSection, view.Sections.Single(item => item.Id is null).Tasks.Select(row => row.Name));
        Assert.Equal(expected.Doing, view.Sections.Single(item => item.Id == section).Tasks.Select(row => row.Name));
    }

    private static async Task<IEnumerable<(long, bool)>> HomesOf(TestWorkspace.Member reader, long task) =>
        (await reader.Tasks.GetTaskAsync(task, Ct)).Homes.Select(home => (home.ProjectId, home.IsInherited));

    private static Task RemoveAsync(TestWorkspace.Member member, (long TaskId, long ProjectId) home) =>
        member.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = home.TaskId, ProjectId = home.ProjectId }, Ct);

    private async Task<IEnumerable<string>> RowsOf(long project) =>
        (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).Sections.SelectMany(section => section.Tasks).Select(row => row.Name);

    /// <summary>A task in the Backlog with a subtask that has one of its own.</summary>
    private async Task<(long Task, long Child, long Grandchild)> AddFamilyAsync()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Thumbnails" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Pick a pose" }, Ct);
        return (task, child, grandchild);
    }
}
