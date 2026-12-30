using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class TeamTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private Caller _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _admin = new Caller(_workspace.Admin.Id, _workspace.Admin.Teams);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_workspace_admin_builds_a_tree_of_any_depth()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        long rigging = await _admin.CreateTeamAsync("Rigging", characters);
        long faces = await _admin.CreateTeamAsync("Faces", rigging);
        HashSet<long> created = [art, characters, rigging, faces];

        TeamList list = await _admin.Teams.GetTeamsAsync(Ct);

        Assert.True(list.CanCreateTopTeam);
        Assert.Equal(
            [("Art", (long?)null), ("Characters", art), ("Faces", rigging), ("Rigging", characters)],
            list.Teams.Where(team => created.Contains(team.Id)).Select(team => (team.Name, team.ParentId)));
        Assert.Equal(TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.Move | TeamRight.SeeWorkload, Find(list, faces).Rights.Rights);
    }

    [Fact]
    public async Task Each_team_lists_who_leads_it_and_how_many_belong_to_it()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        Caller saad = await AddPersonAsync("Saad Al-Qahtani");
        Caller mona = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(saad.AsMemberOf(art, TeamRole.Lead), Ct);
        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(art, TeamRole.Member), Ct);

        TeamList list = await mona.Teams.GetTeamsAsync(Ct);

        Assert.Equal((2, "Saad Al-Qahtani"), (Find(list, art).MemberCount, Assert.Single(Find(list, art).Leads!).Name));
        Assert.Equal(0, Find(list, characters).MemberCount);
        Assert.Empty(Find(list, characters).Leads!);
        IReadOnlyList<TeamRoster> rosters = await mona.Teams.GetRostersAsync(Ct);
        Assert.Equal([("Saad Al-Qahtani", TeamRole.Lead), ("Mona Al-Saud", TeamRole.Member)], rosters.Single(roster => roster.TeamId == art).Members.Select(member => (member.Name, member.Role)));
        Assert.DoesNotContain(rosters, roster => roster.TeamId == characters);
    }

    [Fact]
    public async Task A_deactivated_person_is_left_out_of_their_teams_until_reactivated()
    {
        long art = await _admin.CreateTeamAsync("Art");
        Caller saad = await AddPersonAsync("Saad Al-Qahtani");
        Caller mona = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(saad.AsMemberOf(art, TeamRole.Lead), Ct);
        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(art, TeamRole.Member), Ct);
        IPersonService people = _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser);

        await people.DeactivateAsync(saad.Id, Ct);

        TeamSummary listed = Find(await _admin.Teams.GetTeamsAsync(Ct), art);
        Assert.Equal(1, listed.MemberCount);
        Assert.Empty(listed.Leads!);
        Assert.Equal(["Mona Al-Saud"], (await _admin.Teams.GetMembersAsync(art, Ct)).Select(member => member.Name));
        Assert.Equal(["Mona Al-Saud"], await RosterAsync(art));

        await people.DeactivateAsync(mona.Id, Ct);
        Assert.Empty(await RosterAsync(art));

        await people.ReactivateAsync(saad.Id, Ct);
        Assert.Equal([(saad.Id, TeamRole.Lead)], (await _admin.Teams.GetMembersAsync(art, Ct)).Select(member => (member.PersonId, member.Role)));
        Assert.Equal(["Saad Al-Qahtani"], Find(await _admin.Teams.GetTeamsAsync(Ct), art).Leads!.Select(lead => lead.Name));

        async Task<IEnumerable<string>> RosterAsync(long teamId) =>
            (await _admin.Teams.GetRostersAsync(Ct)).Where(roster => roster.TeamId == teamId).SelectMany(roster => roster.Members).Select(member => member.Name);
    }

    [Fact]
    public async Task Those_who_manage_a_team_read_how_many_tasks_a_Departure_sends_to_Needs_reassignment()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long engineering = await _admin.CreateTeamAsync("Engineering");
        TestWorkspace.Member mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = engineering, PersonId = mona.Id, Role = TeamRole.Member }, Ct);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Saad Al-Qahtani", (art, TeamRole.Lead));
        long hidden = await mona.CreateProjectAsync("Hidden", (engineering, ItemVisibility.Private));
        long own = await mona.CreateProjectAsync("Spring", art);
        await mona.QuickAddOwnAsync(own, "Open");
        long elsewhere = await mona.QuickAddAsync(hidden, "Through the other team");
        await mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = elsewhere, TeamId = engineering, PersonId = mona.Id }, Ct);
        long secret = await mona.QuickAddAsync(hidden, "Private, through Art");
        await mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = secret, TeamId = art, PersonId = mona.Id }, Ct);
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await mona.QuickAddOwnAsync(own, "Closed"), Status = WorkStatus.Done }, Ct);
        await mona.QuickAddAsync(own, "Nobody's");

        Assert.Equal(2, await lead.Teams.CountTasksLeftByAsync(art, mona.Id, Ct));
        Assert.Equal(0, await lead.Teams.CountTasksLeftByAsync(art, lead.Id, Ct));
        await AssertRefusedAsync(Refusal.MembershipChangeNotAllowed, () => mona.Teams.CountTasksLeftByAsync(art, mona.Id, Ct));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => lead.Teams.CountTasksLeftByAsync(TestWorkspace.UNKNOWN_ID, mona.Id, Ct));

        await lead.Teams.RemoveMemberAsync(art, mona.Id, Ct);
        Assert.Equal(0, await lead.Teams.CountTasksLeftByAsync(art, mona.Id, Ct));
    }

    [Fact]
    public async Task A_workspace_admin_and_a_lead_of_the_team_or_one_above_rename_it_and_nobody_else_does()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        Caller saad = await AddPersonAsync("Saad Al-Qahtani");
        Caller mona = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(saad.AsMemberOf(art, TeamRole.Lead), Ct);
        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(characters, TeamRole.Member), Ct);

        await _admin.Teams.RenameTeamAsync(new TeamNameForm { TeamId = art, Name = "Art direction" }, Ct);
        await saad.Teams.RenameTeamAsync(new TeamNameForm { TeamId = characters, Name = "  Creatures " }, Ct);

        await AssertRefusedAsync(Refusal.TeamRenameNotAllowed, () => mona.Teams.RenameTeamAsync(new TeamNameForm { TeamId = characters, Name = "Mine" }, Ct));
        await AssertRefusedAsync(Refusal.MissingTeamName, () => saad.Teams.RenameTeamAsync(new TeamNameForm { TeamId = characters, Name = " " }, Ct));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => saad.Teams.RenameTeamAsync(new TeamNameForm { TeamId = TestWorkspace.UNKNOWN_ID, Name = "Nowhere" }, Ct));
        TeamList list = await mona.Teams.GetTeamsAsync(Ct);
        Assert.Equal(("Art direction", "Creatures"), (Find(list, art).Name, Find(list, characters).Name));
    }

    [Fact]
    public async Task Only_a_workspace_admin_creates_a_team_at_the_top_of_the_tree()
    {
        long art = await _admin.CreateTeamAsync("Art");
        Caller lead = await AddPersonAsync("Saad Al-Qahtani");
        await _admin.Teams.SetMemberAsync(lead.AsMemberOf(art, TeamRole.Lead), Ct);

        await AssertRefusedAsync(Refusal.TeamCreationNotAllowed, () => lead.CreateTeamAsync("Shadow art"));
        Assert.False((await lead.Teams.GetTeamsAsync(Ct)).CanCreateTopTeam);
    }

    [Fact]
    public async Task A_lead_creates_sub_teams_below_their_team_and_nowhere_else()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long engineering = await _admin.CreateTeamAsync("Engineering");
        Caller lead = await AddPersonAsync("Saad Al-Qahtani");
        await _admin.Teams.SetMemberAsync(lead.AsMemberOf(art, TeamRole.Lead), Ct);

        long characters = await lead.CreateTeamAsync("Characters", art);
        long rigging = await lead.CreateTeamAsync("Rigging", characters);

        Assert.Equal(characters, Find(await lead.Teams.GetTeamsAsync(Ct), rigging).ParentId);
        await AssertRefusedAsync(Refusal.TeamCreationNotAllowed, () => lead.CreateTeamAsync("Tools", engineering));
    }

    [Theory]
    [InlineData(TeamRole.Dispatcher)]
    [InlineData(TeamRole.Member)]
    [InlineData(TeamRole.Guest)]
    public async Task Nobody_but_a_lead_or_admin_creates_sub_teams_or_changes_who_belongs(TeamRole role)
    {
        long art = await _admin.CreateTeamAsync("Art");
        Caller person = await AddPersonAsync("Mona Al-Saud");
        Caller other = await AddPersonAsync("Omar Haddad");
        await _admin.Teams.SetMemberAsync(person.AsMemberOf(art, role), Ct);

        await AssertRefusedAsync(Refusal.TeamCreationNotAllowed, () => person.CreateTeamAsync("Characters", art));
        await AssertRefusedAsync(Refusal.MembershipChangeNotAllowed, () => person.Teams.SetMemberAsync(other.AsMemberOf(art, TeamRole.Member), Ct));
        await AssertRefusedAsync(Refusal.MembershipChangeNotAllowed, () => person.Teams.RemoveMemberAsync(art, person.Id, Ct));
    }

    [Fact]
    public async Task Admins_and_leads_add_people_set_their_role_and_remove_them()
    {
        long art = await _admin.CreateTeamAsync("Art");
        Caller lead = await AddPersonAsync("Saad Al-Qahtani");
        Caller mona = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(lead.AsMemberOf(art, TeamRole.Lead), Ct);

        await lead.Teams.SetMemberAsync(mona.AsMemberOf(art, TeamRole.Guest), Ct);
        await lead.Teams.SetMemberAsync(mona.AsMemberOf(art, TeamRole.Dispatcher), Ct);
        Assert.Equal(
            [("Saad Al-Qahtani", TeamRole.Lead), ("Mona Al-Saud", TeamRole.Dispatcher)],
            (await mona.Teams.GetMembersAsync(art, Ct)).Select(member => (member.Name, member.Role)));

        await lead.Teams.RemoveMemberAsync(art, mona.Id, Ct);
        await _admin.Teams.RemoveMemberAsync(art, lead.Id, Ct);
        Assert.Empty(await _admin.Teams.GetMembersAsync(art, Ct));
    }

    [Fact]
    public async Task A_parent_lead_acts_as_lead_and_Dispatcher_of_every_team_below()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        long rigging = await _admin.CreateTeamAsync("Rigging", characters);
        long engineering = await _admin.CreateTeamAsync("Engineering");
        Caller artDirector = await AddPersonAsync("Saad Al-Qahtani");
        Caller rigger = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(artDirector.AsMemberOf(art, TeamRole.Lead), Ct);

        await artDirector.Teams.SetMemberAsync(rigger.AsMemberOf(rigging, TeamRole.Member), Ct);
        long faces = await artDirector.CreateTeamAsync("Faces", rigging);

        TeamList list = await artDirector.Teams.GetTeamsAsync(Ct);
        Assert.All([characters, rigging, faces], team =>
            Assert.Equal(new TeamRights(null, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers | TeamRight.CreateSubTeam | TeamRight.WorkOnProjects | TeamRight.SeeWorkload), Find(list, team).Rights));
        Assert.Equal(TeamRights.NONE, Find(list, engineering).Rights);
        await AssertRefusedAsync(Refusal.MembershipChangeNotAllowed, () => artDirector.Teams.SetMemberAsync(rigger.AsMemberOf(engineering, TeamRole.Member), Ct));
    }

    [Fact]
    public async Task A_sub_teams_members_are_not_members_of_its_parent()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        Caller rigger = await AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(rigger.AsMemberOf(characters, TeamRole.Lead), Ct);

        Assert.Empty(await _admin.Teams.GetMembersAsync(art, Ct));
        TeamList list = await rigger.Teams.GetTeamsAsync(Ct);
        Assert.Equal(TeamRights.NONE, Find(list, art).Rights);
        Assert.Equal(TeamRole.Lead, Find(list, characters).Rights.Role);
    }

    [Fact]
    public async Task A_person_belongs_to_several_teams_with_a_role_in_each()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long engineering = await _admin.CreateTeamAsync("Engineering");
        long qa = await _admin.CreateTeamAsync("QA");
        Caller mona = await AddPersonAsync("Mona Al-Saud");

        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(art, TeamRole.Lead), Ct);
        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(engineering, TeamRole.Member), Ct);
        await _admin.Teams.SetMemberAsync(mona.AsMemberOf(qa, TeamRole.Guest), Ct);

        TeamList list = await mona.Teams.GetTeamsAsync(Ct);
        Assert.Equal([TeamRole.Lead, TeamRole.Member, TeamRole.Guest], new[] { art, engineering, qa }.Select(team => Find(list, team).Rights.Role));
    }

    [Fact]
    public async Task Every_caller_gets_the_same_answer_to_what_a_person_may_do_to_a_team()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        Caller artDirector = await AddPersonAsync("Saad Al-Qahtani");
        await _admin.Teams.SetMemberAsync(artDirector.AsMemberOf(art, TeamRole.Lead), Ct);

        using IServiceScope scope = _workspace.Server.Services.CreateScope();
        ITeamRights rights = scope.ServiceProvider.GetRequiredService<ITeamRights>();

        Assert.Equal(Find(await artDirector.Teams.GetTeamsAsync(Ct), characters).Rights, await rights.GetAsync(artDirector.Id, characters, Ct));
        Assert.Equal(TeamRights.NONE, await rights.GetAsync(artDirector.Id, TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_workspace_admin_moves_a_team_with_everything_below_it()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        long rigging = await _admin.CreateTeamAsync("Rigging", characters);
        long animation = await _admin.CreateTeamAsync("Animation");

        await _admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = characters, ParentId = animation }, Ct);
        await _admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = art, ParentId = rigging }, Ct);
        await _admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = animation, ParentId = null }, Ct);

        TeamList list = await _admin.Teams.GetTeamsAsync(Ct);
        Assert.Equal([null, animation, characters, rigging], new[] { animation, characters, rigging, art }.Select(team => Find(list, team).ParentId));
    }

    [Fact]
    public async Task A_team_never_goes_under_itself_or_a_team_below_it()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        long rigging = await _admin.CreateTeamAsync("Rigging", characters);

        await AssertRefusedAsync(Refusal.TeamBelowItself, () => _admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = art, ParentId = rigging }, Ct));
        await AssertRefusedAsync(Refusal.TeamBelowItself, () => _admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = art, ParentId = art }, Ct));
        Assert.Null(Find(await _admin.Teams.GetTeamsAsync(Ct), art).ParentId);
    }

    [Fact]
    public async Task Only_a_workspace_admin_moves_a_team()
    {
        long art = await _admin.CreateTeamAsync("Art");
        long characters = await _admin.CreateTeamAsync("Characters", art);
        long environments = await _admin.CreateTeamAsync("Environments", art);
        Caller artDirector = await AddPersonAsync("Saad Al-Qahtani");
        await _admin.Teams.SetMemberAsync(artDirector.AsMemberOf(art, TeamRole.Lead), Ct);

        await AssertRefusedAsync(Refusal.TeamMoveNotAllowed,
            () => artDirector.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = characters, ParentId = environments }, Ct));
    }

    [Fact]
    public async Task Unknown_teams_and_people_and_blank_names_are_refused()
    {
        long art = await _admin.CreateTeamAsync("Art");

        await AssertRefusedAsync(Refusal.MissingTeamName, () => _admin.CreateTeamAsync("   "));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => _admin.CreateTeamAsync("Characters", TestWorkspace.UNKNOWN_ID));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => _admin.Teams.GetMembersAsync(TestWorkspace.UNKNOWN_ID, Ct));
        await AssertRefusedAsync(Refusal.UnknownPerson,
            () => _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = TestWorkspace.UNKNOWN_ID, Role = TeamRole.Member }, Ct));
        await AssertRefusedAsync(Refusal.UnknownPerson, () => _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, Role = TeamRole.Member }, Ct));
        await AssertRefusedAsync(Refusal.UnknownRole,
            () => _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = _admin.Id, Role = (TeamRole)42 }, Ct));
    }

    [Fact]
    public async Task Anyone_signed_in_sees_every_person_to_pick_from()
    {
        Caller mona = await AddPersonAsync("Mona Al-Saud");

        IReadOnlyList<PersonSummary> people = await mona.Teams.GetPeopleAsync(Ct);

        Assert.Contains(people, person => person.Id == _admin.Id && person.Name == "Huda Al-Harbi");
        Assert.Contains(people, person => person.Id == mona.Id && person.Name == "Mona Al-Saud");
    }

    private static TeamSummary Find(TeamList list, long teamId) => list.Teams.Single(team => team.Id == teamId);

    private static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private async Task<Caller> AddPersonAsync(string name)
    {
        TestWorkspace.Member person = await _workspace.AddPersonAsync(name);
        return new Caller(person.Id, person.Teams);
    }

    /// <summary>A signed-in person and the team service as their browser calls it.</summary>
    private sealed record Caller(long Id, ITeamService Teams)
    {
        public Task<long> CreateTeamAsync(string name, long? parentId = null) =>
            Teams.CreateTeamAsync(new NewTeamForm { Name = name, ParentId = parentId }, Ct);

        /// <summary>This person's membership of <paramref name="teamId" /> with <paramref name="role" />.</summary>
        public MembershipForm AsMemberOf(long teamId, TeamRole role) => new() { TeamId = teamId, PersonId = Id, Role = role };
    }
}
