using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class AssignmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", _art), "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_member_assigns_a_teammate_directly()
    {
        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee);

        await _mona.AssignAsync(_task, _huda.Id);

        Assert.Equal(("Huda Karim", _huda.Id), ((await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Name, (await _huda.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id));
    }

    [Fact]
    public async Task A_projects_rows_and_a_tasks_subtasks_name_who_each_is_assigned_to()
    {
        long project = (await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId;
        await _mona.QuickAddAsync(project, "Ink the hero");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick a pose" }, Ct);
        await _mona.AssignAsync(_task, _huda.Id);
        await _mona.AssignAsync(subtask, _mona.Id);

        ProjectDetail detail = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct);

        Assert.Equal(["Huda Karim", null], detail.Sections.SelectMany(section => section.Tasks).Select(task => task.Assignee?.Name));
        Assert.Equal("Mona Al-Saud", Assert.Single((await _mona.Tasks.GetTaskAsync(_task, Ct)).Subtasks).Assignee?.Name);
    }

    [Fact]
    public async Task In_a_lead_only_team_only_the_lead_and_Dispatchers_assign()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Dana Omar", (_art, TeamRole.Dispatcher));
        await _workspace.MakeLeadOnlyAsync(_art);

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _mona.AssignAsync(_task, _huda.Id));
        await lead.AssignAsync(_task, _huda.Id);
        await dispatcher.AssignAsync(_task, _mona.Id);

        Assert.Equal(_mona.Id, (await _huda.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task A_parent_lead_assigns_in_a_lead_only_team_below()
    {
        long characters = await _workspace.CreateTeamAsync("Characters", _art);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (characters, TeamRole.Member));
        long task = await lina.QuickAddAsync(await lina.CreateProjectAsync("Heroes", characters), "Sculpt");
        await _workspace.MakeLeadOnlyAsync(characters);

        await lina.AssignAsync(task, sara.Id);

        Assert.Equal(sara.Id, (await lina.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task A_Guest_of_a_team_who_leads_a_team_above_assigns_in_it()
    {
        long characters = await _workspace.CreateTeamAsync("Characters", _art);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = characters, PersonId = lina.Id, Role = TeamRole.Guest }, Ct);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (characters, TeamRole.Member));
        long task = await sara.QuickAddAsync(await sara.CreateProjectAsync("Heroes", characters), "Sculpt");
        await _workspace.MakeLeadOnlyAsync(characters);

        await lina.AssignAsync(task, sara.Id);

        Assert.Equal(sara.Id, (await lina.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task A_parent_lead_is_not_assigned_in_a_team_below_without_a_membership_there_but_suggested_to_their_own_team()
    {
        long characters = await _workspace.CreateTeamAsync("Characters", _art);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (characters, TeamRole.Member));
        long task = await sara.QuickAddAsync(await sara.CreateProjectAsync("Heroes", characters), "Sculpt");

        Assert.DoesNotContain(lina.Id, (await sara.Tasks.GetAssignableAsync(task, Ct)).Select(person => person.Id));
        await sara.AssignAsync(task, lina.Id);

        TaskDetail detail = await sara.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((null, "Art", lina.Id), (detail.Assignee?.Id, detail.AssigneeTeam!.Name, detail.SuggestedAssignee!.Id));
    }

    [Fact]
    public async Task The_assignable_people_are_the_team_without_Guests_for_someone_who_may_assign()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));

        Assert.Equal(["Huda Karim", "Mona Al-Saud"], (await _mona.Tasks.GetAssignableAsync(_task, Ct)).Select(person => person.Name));
        Assert.Empty(await guest.Tasks.GetAssignableAsync(_task, Ct));
        Assert.True((await _mona.Tasks.GetTaskAsync(_task, Ct)).CanAssign);
        Assert.False((await guest.Tasks.GetTaskAsync(_task, Ct)).CanAssign);
    }

    [Fact]
    public async Task Guests_never_assign_and_are_never_assigned()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => guest.AssignAsync(_task, _huda.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotBeAssigned, () => _mona.AssignAsync(_task, guest.Id));
        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee);
    }

    [Fact]
    public async Task Outsiders_do_not_assign_and_unknown_people_and_tasks_are_refused()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => outsider.AssignAsync(_task, _huda.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.AssignAsync(_task, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.AssignAsync(TestWorkspace.UNKNOWN_ID, _huda.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task }, Ct));
    }
}
