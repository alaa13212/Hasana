using Hasana.Application.Deletion;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The people someone last assigned tasks to, whom the assignee picker offers as recent.</summary>
public sealed class RecentAssigneeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lead = null!;
    private long _art;
    private long _research;
    private long _project;
    private long _task;

    /// <summary>The lead leads Art and is a member of Research.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _research = await _workspace.CreateTeamAsync("Research");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await SeatAsync(_lead, (_research, TeamRole.Member));
        _project = await _lead.CreateProjectAsync("Spring release", _art);
        _task = await _lead.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_last_five_other_people_come_most_recent_first_and_each_once()
    {
        Assert.Empty(await RecentAsync(_lead, _task));

        List<TestWorkspace.Member> people = [];
        foreach (string name in new[] { "Aya Nasser", "Badr Salem", "Dana Karim", "Eyad Omar", "Farah Saad", "Ghada Amin" })
            people.Add(await _workspace.AddPersonToAsync(name, (_art, TeamRole.Member)));

        foreach (TestWorkspace.Member person in people)
            await AssignNewAsync(_lead, person);

        await AssignNewAsync(_lead, _lead);
        await AssignNewAsync(_lead, people[2]);
        await AssignNewAsync(people[0], people[1]);

        Assert.Equal([people[2].Id, people[5].Id, people[4].Id, people[3].Id, people[1].Id], await RecentAsync(_lead, _task));
        Assert.Equal([people[1].Id], await RecentAsync(people[0], _task));
    }

    [Fact]
    public async Task A_deactivated_person_stays_out_and_leaves_room_for_five_others()
    {
        List<TestWorkspace.Member> people = [];
        foreach (string name in new[] { "Aya Nasser", "Badr Salem", "Dana Karim", "Eyad Omar", "Farah Saad", "Ghada Amin" })
            people.Add(await _workspace.AddPersonToAsync(name, (_art, TeamRole.Member)));

        foreach (TestWorkspace.Member person in people)
            await AssignNewAsync(_lead, person);

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(people[5].Id, Ct);

        Assert.Equal([people[4].Id, people[3].Id, people[2].Id, people[1].Id, people[0].Id], await RecentAsync(_lead, _task));
    }

    [Fact]
    public async Task Assignments_on_the_Workload_by_their_agent_and_of_tasks_since_deleted_count()
    {
        TestWorkspace.Member dragged = await _workspace.AddPersonToAsync("Aya Nasser", (_art, TeamRole.Member));
        TestWorkspace.Member byAgent = await _workspace.AddPersonToAsync("Badr Salem", (_art, TeamRole.Member));
        TestWorkspace.Member onDeleted = await _workspace.AddPersonToAsync("Dana Karim", (_art, TeamRole.Member));
        long planned = await _lead.QuickAddOwnAsync(_project, "Planned");
        await _lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = planned, PersonId = _lead.Id, DueDate = new DateOnly(2026, 12, 10) }, Ct);
        await _workspace.Server.Api<IWorkloadMoveService>(_lead.Browser).MoveAsync(
            new WorkloadMoveForm { Scope = WorkloadScope.OfTeam(_art), TaskId = planned, Seat = new WorkloadSeat(_art, dragged.Id) }, Ct);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_lead.Browser)).AccessToken);
        await agent.CallOkAsync("test_assign", new { taskId = await _lead.QuickAddAsync(_project, "Agent's"), personId = byAgent.Id });
        long deleted = await AssignNewAsync(_lead, onDeleted);
        await _workspace.Server.Api<IDeletionService>(_lead.Browser).DeleteTaskAsync(deleted, Ct);

        Assert.Equal([onDeleted.Id, byAgent.Id, dragged.Id], await RecentAsync(_lead, _task));
    }

    [Fact]
    public async Task Teams_and_suggested_assignees_do_not_count()
    {
        long sales = await _workspace.CreateTeamAsync("Sales");
        TestWorkspace.Member seller = await _workspace.AddPersonToAsync("Aya Nasser", (sales, TeamRole.Member));
        await AssignNewAsync(_lead, seller);
        await _lead.AssignTeamAsync(await _lead.QuickAddAsync(_project, "For Research"), _research);

        Assert.Empty(await RecentAsync(_lead, _task));
    }

    [Fact]
    public async Task Only_people_who_can_still_be_assigned_show_and_a_team_only_read_fills_up_from_the_team()
    {
        long sales = await _workspace.CreateTeamAsync("Sales");
        await SeatAsync(_lead, (sales, TeamRole.Member));
        TestWorkspace.Member teammate = await _workspace.AddPersonToAsync("Aya Nasser", (_art, TeamRole.Member));
        TestWorkspace.Member gone = await _workspace.AddPersonToAsync("Badr Salem", (_art, TeamRole.Member));
        TestWorkspace.Member nowGuest = await _workspace.AddPersonToAsync("Dana Karim", (_art, TeamRole.Member));
        TestWorkspace.Member outOfReach = await _workspace.AddPersonToAsync("Eyad Omar", (sales, TeamRole.Member));
        List<TestWorkspace.Member> researchers = [];
        foreach (string name in new[] { "Farah Saad", "Ghada Amin", "Hadi Zaid", "Iman Faris", "Jana Rashid" })
            researchers.Add(await _workspace.AddPersonToAsync(name, (_research, TeamRole.Member)));

        foreach (TestWorkspace.Member person in new[] { teammate, gone, nowGuest, outOfReach }.Concat(researchers))
            await AssignNewAsync(_lead, person);

        await SeatAsync(nowGuest, (_art, TeamRole.Guest));
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, gone.Id, Ct);
        await _workspace.MakeLeadOnlyAsync(sales);

        Assert.Equal(researchers.Select(person => person.Id).Reverse(), await RecentAsync(_lead, _task));
        Assert.Equal([new RecentAssignee(teammate.Id, _art)], await _lead.Tasks.GetRecentAssigneesAsync(_task, true, Ct));

        await _lead.AssignAsync(_task, teammate.Id);
        await _lead.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        Assert.Equal([teammate.Id], await RecentAsync(_lead, _task));
    }

    [Fact]
    public async Task Someone_in_several_teams_comes_with_the_team_that_assigning_them_places_the_task_in()
    {
        TestWorkspace.Member both = await _workspace.AddPersonToAsync("Aya Nasser", (_art, TeamRole.Member));
        await SeatAsync(both, (_research, TeamRole.Member));
        TestWorkspace.Member researcher = await _workspace.AddPersonToAsync("Badr Salem", (_research, TeamRole.Member));
        long archive = await _workspace.CreateTeamAsync("Archive");
        await SeatAsync(researcher, (archive, TeamRole.Member));
        await AssignNewAsync(_lead, both);
        await AssignNewAsync(_lead, researcher);

        IReadOnlyList<RecentAssignee> recent = await _lead.Tasks.GetRecentAssigneesAsync(_task, false, Ct);
        await _lead.AssignAsync(_task, researcher.Id);

        Assert.Equal([new RecentAssignee(researcher.Id, _research), new RecentAssignee(both.Id, _art)], recent);
        Assert.Equal(_research, (await _lead.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam!.Id);
    }

    [Fact]
    public async Task Whoever_may_not_assign_the_task_reads_nobody_and_a_hidden_task_is_unknown()
    {
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Aya Nasser", (_art, TeamRole.Member));
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Badr Salem");
        await AssignNewAsync(member, _lead);
        long waiting = await _lead.QuickAddAsync(_project, "Waiting");
        await _lead.AssignTeamAsync(waiting, _art);
        long hidden = await _lead.QuickAddAsync(await _lead.CreateProjectAsync("Confidential", (_art, ItemVisibility.Private)), "Hidden");

        Assert.Equal([_lead.Id], await RecentAsync(member, _task));
        Assert.Empty(await RecentAsync(member, waiting));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RecentAsync(outsider, hidden));

        await _workspace.MakeLeadOnlyAsync(_art);
        Assert.Empty(await RecentAsync(member, _task));
    }

    private static async Task<List<long>> RecentAsync(TestWorkspace.Member reader, long taskId) =>
        (await reader.Tasks.GetRecentAssigneesAsync(taskId, false, Ct)).Select(recent => recent.PersonId).ToList();

    private async Task<long> AssignNewAsync(TestWorkspace.Member assigner, TestWorkspace.Member assignee)
    {
        long task = await _lead.QuickAddAsync(_project, "Work");
        await assigner.AssignAsync(task, assignee.Id);
        return task;
    }

    private Task SeatAsync(TestWorkspace.Member person, (long TeamId, TeamRole Role) seat) =>
        _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = seat.TeamId, PersonId = person.Id, Role = seat.Role }, Ct);
}
