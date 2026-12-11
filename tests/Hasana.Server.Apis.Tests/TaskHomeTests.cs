using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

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
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task + 100, ProjectId = _delivery }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _delivery + 100 }, Ct));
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
    public async Task A_subtask_cannot_be_added_to_a_project_of_its_own()
    {
        long task = await _mona.QuickAddAsync(_backlog, "Sketch the hero");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Thumbnails" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _huda.Homes.AddHomeAsync(new AddHomeForm { TaskId = subtask, ProjectId = _delivery }, Ct));
    }

    [Fact]
    public async Task A_private_task_is_read_by_the_people_who_read_the_other_project_it_lives_in()
    {
        long engineering = (await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _delivery }, Ct)).TeamId;
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ProjectVisibility.Private));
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
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ProjectVisibility.Private));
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
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ProjectVisibility.Private));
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
        long secret = await _huda.CreateProjectAsync("Reorg", (engineering, ProjectVisibility.Private));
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

        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = sketch, ProjectId = _backlog, SectionId = doing, Position = 1 }, Ct);
        await AssertColumnsAsync(doing, (["Ink", "Colour"], ["Sketch", "Polish"]));

        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = colour, ProjectId = _backlog, SectionId = null, Position = 1 }, Ct);
        await AssertColumnsAsync(doing, (["Colour", "Ink"], ["Sketch", "Polish"]));

        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = sketch, ProjectId = _backlog, SectionId = doing, Position = 99 }, Ct);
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

    private async Task AssertColumnsAsync(long section, (string[] NoSection, string[] Doing) expected)
    {
        ProjectDetail view = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _backlog }, Ct);
        Assert.Equal(expected.NoSection, view.Sections.Single(item => item.Id is null).Tasks.Select(row => row.Name));
        Assert.Equal(expected.Doing, view.Sections.Single(item => item.Id == section).Tasks.Select(row => row.Name));
    }
}
