using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the combined read of an opened task answers, and that no right it read outlives it: Sara leads Studio, Mona belongs to Art below it and Omar to no team.</summary>
public sealed class TaskPaneServiceTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    /// <summary>The query for the standing and roles the caller has.</summary>
    private const string CALLER_ROLES = "SELECT p.is_workspace_admin AND p.deactivated_at IS NULL, s.team_id, s.role";

    private long _studio;
    private long _art;
    private long _task;
    private long _hiddenTask;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;

    private ITeamService AdminTeams => Workspace.Admin.Teams;

    [Fact]
    public async Task A_task_that_cannot_be_read_is_refused_as_unknown()
    {
        await AddCastAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => PaneAsync(_omar, _hiddenTask));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => PaneAsync(_mona, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task What_the_caller_may_do_is_read_once_for_a_task_and_once_for_the_whole_pane()
    {
        await AddCastAsync();

        await Queries.OfAsync(() => _mona.Tasks.GetTaskAsync(_task, Ct));
        int forTask = Queries.OfText(CALLER_ROLES);
        await Queries.OfAsync(() => PaneAsync(_mona, _task));

        Assert.Equal((1, 1), (forTask, Queries.OfText(CALLER_ROLES)));
    }

    [Fact]
    public async Task A_lead_loses_and_regains_sight_with_the_role()
    {
        await AddCastAsync();
        Assert.True(await SeesHiddenAsync());

        await AdminTeams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _sara.Id, Role = TeamRole.Member }, Ct);
        Assert.False(await SeesHiddenAsync());

        await AdminTeams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _sara.Id, Role = TeamRole.Lead }, Ct);
        Assert.True(await SeesHiddenAsync());
    }

    [Fact]
    public async Task A_lead_loses_sight_with_the_membership()
    {
        await AddCastAsync();
        Assert.True(await SeesHiddenAsync());

        await AdminTeams.RemoveMemberAsync(_studio, _sara.Id, Ct);

        Assert.False(await SeesHiddenAsync());
    }

    [Fact]
    public async Task A_lead_loses_sight_of_a_team_moved_from_below_theirs()
    {
        await AddCastAsync();
        Assert.True(await SeesHiddenAsync());

        await AdminTeams.MoveTeamAsync(new MoveTeamForm { TeamId = _art, ParentId = null }, Ct);

        Assert.False(await SeesHiddenAsync());
    }

    [Fact]
    public async Task An_admin_loses_sight_with_the_admin_rights()
    {
        await AddCastAsync();
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Al-Saud");
        await PaneAsync(noor, _hiddenTask);

        await SetAdminAsync(noor.Id, false);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => PaneAsync(noor, _hiddenTask));
    }

    [Fact]
    public async Task What_steps_share_ends_with_them_and_is_kept_apart_by_person()
    {
        await AddCastAsync();
        await using HasanaDbContext db = Workspace.OpenDatabase();
        SharedReads reads = new(db);
        await using HasanaDbContext elsewhere = Workspace.OpenDatabase();

        await reads.ShareAsync(async () =>
        {
            Assert.Equal((true, false), (await LeadsStudioAsync(_sara), await LeadsStudioAsync(_mona)));
            await elsewhere.TeamMemberships.Where(membership => membership.PersonId == _sara.Id).ExecuteDeleteAsync(Ct);
            await SetAdminAsync(_sara.Id, true);
            await elsewhere.Teams.Where(team => team.Id == _art).ExecuteUpdateAsync(set => set.SetProperty(team => team.ParentId, (long?)null), Ct);
        });

        await reads.ShareAsync(async () =>
        {
            WorkspaceStanding standing = await StandingAsync(_sara);
            Assert.Equal((true, false), (standing.IsWorkspaceAdmin, standing.Roles.ContainsKey(_studio)));
        });

        Task<WorkspaceStanding> StandingAsync(TestWorkspace.Member member) => reads.RightsOnceAsync(member.Id, () => db.ReadStandingAsync(member.Id, Ct));

        async Task<bool> LeadsStudioAsync(TestWorkspace.Member member) =>
            (await StandingAsync(member)).Roles.GetValueOrDefault(_studio, TeamRole.Member) == TeamRole.Lead;
    }

    private async Task SetAdminAsync(long personId, bool isAdmin)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.People.Where(person => person.Id == personId).ExecuteUpdateAsync(set => set.SetProperty(person => person.IsWorkspaceAdmin, isAdmin), Ct);
    }

    private Task<TaskPaneReading> PaneAsync(TestWorkspace.Member member, long taskId) =>
        Workspace.Server.Api<ITaskPaneService>(member.Browser).GetPaneAsync(new TaskPaneQuery { TaskId = taskId }, Ct);

    /// <summary>Whether Sara, who sees Art's private projects only by leading the team above, can open the task in one.</summary>
    private async Task<bool> SeesHiddenAsync() => await TestWorkspace.OutcomeAsync(() => PaneAsync(_sara, _hiddenTask)) is null;

    private async Task AddCastAsync()
    {
        _studio = await Workspace.CreateTeamAsync("Studio");
        _art = await Workspace.CreateTeamAsync("Art", _studio);
        _sara = await Workspace.AddPersonToAsync("Sara Nasser", (_studio, TeamRole.Lead));
        _mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await Workspace.AddPersonAsync("Omar Haddad");
        TestWorkspace.Member lina = await Workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", _art), "Draw the hero");
        _hiddenTask = await lina.QuickAddAsync(await lina.CreateProjectAsync("Budget", (_art, ItemVisibility.Private)), "Agree the budget");
    }
}
