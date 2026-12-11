using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class VisibilityTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _art;
    private long _characters;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _characters = await _workspace.CreateTeamAsync("Characters", _art);
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_project_is_public_to_the_workspace_unless_it_is_made_private()
    {
        long open = await _mona.CreateProjectAsync("Spring release", _art);
        long secret = await _mona.CreatePrivateProjectAsync("Reorganisation", _art);

        Assert.Equal([open], (await _omar.Projects.GetProjectsAsync(Ct)).Select(project => project.Id));
        Assert.Equal([open, secret], (await _mona.Projects.GetProjectsAsync(Ct)).Select(project => project.Id).Order());
        Assert.Equal(ProjectVisibility.Private, (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct)).Visibility);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct));
    }

    [Fact]
    public async Task A_task_and_its_subtasks_in_a_private_project_are_unknown_to_anyone_who_cannot_read_the_project()
    {
        long secret = await _mona.CreatePrivateProjectAsync("Reorganisation", _art);
        long task = await _mona.QuickAddAsync(secret, "Merge teams");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Tell everyone" }, Ct);

        Assert.Equal("Merge teams", (await _mona.Tasks.GetTaskAsync(task, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(subtask, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Sneak" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.QuickAddAsync(secret, "Sneak"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.AddSectionAsync(new NewSectionForm { ProjectId = secret, Name = "Sneak" }, Ct));
    }

    [Fact]
    public async Task A_private_project_is_read_by_those_who_work_on_its_team_including_leads_above_but_not_guests_or_admins_without_a_role()
    {
        TestWorkspace.Member rigger = await _workspace.AddPersonToAsync("Zaid Mansour", (_characters, TeamRole.Member));
        long secret = await rigger.CreatePrivateProjectAsync("Reorganisation", _characters);
        TestWorkspace.Member artLead = await _workspace.AddPersonToAsync("Saad Al-Qahtani", (_art, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Huda Nasser", (_characters, TeamRole.Dispatcher));
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Layla Farouk", (_characters, TeamRole.Guest));

        foreach (TestWorkspace.Member reader in new[] { artLead, dispatcher })
            Assert.Equal([secret], (await reader.Projects.GetProjectsAsync(Ct)).Select(project => project.Id));

        foreach (TestWorkspace.Member outsider in new[] { guest, _workspace.Admin })
            Assert.Empty(await outsider.Projects.GetProjectsAsync(Ct));
    }
}
