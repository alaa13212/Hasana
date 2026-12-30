using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectRoleTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _public;
    private long _private;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_studio, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _public = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Any_reader_is_given_one_role_the_Project_owner_s_showing_first_and_nobody_is_told()
    {
        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));
        await GiveAsync(_mona, (_public, _guest.Id, "Copy"));
        await GiveAsync(_mona, (_public, _mona.Id, "Producer"));
        await GiveAsync(_lina, (_public, _omar.Id, " Design and QA "));

        ProjectOverview seen = await OverviewAsync(_omar, _public);

        Assert.Equal([("Mona Al-Saud", "Producer"), ("Huda Karim", "Copy"), ("Omar Haddad", "Design and QA")],
            seen.Roles.Select(role => (role.Person.Name, role.Label)));
        Assert.Empty(await ToldAsync(_omar));
        Assert.Empty(await ToldAsync(_guest));
        Assert.False(seen.CanEdit);
    }

    [Fact]
    public async Task A_role_grants_nothing_and_only_who_may_read_the_project_is_given_one()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectRolePersonCannotRead, () => GiveAsync(_mona, (_private, _omar.Id, "Designer")));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectRolePersonCannotRead, () => GiveAsync(_mona, (_private, _guest.Id, "Designer")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => GiveAsync(_mona, (_public, TestWorkspace.UNKNOWN_ID, "Designer")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProjectRole, () => GiveAsync(_mona, (_public, _omar.Id, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectRoleTooLong, () => GiveAsync(_mona, (_public, _omar.Id, new string('a', ProjectRole.MAX_LABEL_LENGTH + 1))));
        await GiveAsync(_mona, (_public, _omar.Id, "Lead of everything"));

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => GiveAsync(_omar, (_public, _omar.Id, "Owner")));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Roles(_guest).RemoveRoleAsync(_public, _omar.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Roles(_guest).GetRoleCandidatesAsync(_public, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => GiveAsync(_omar, (_private, _omar.Id, "Owner")));
    }

    [Fact]
    public async Task The_candidates_are_those_who_may_read_the_project()
    {
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _private, PersonId = _guest.Id }, Ct);

        IReadOnlyList<PersonSummary> ofPrivate = await Roles(_mona).GetRoleCandidatesAsync(_private, Ct);
        IReadOnlyList<PersonSummary> ofPublic = await Roles(_mona).GetRoleCandidatesAsync(_public, Ct);

        Assert.Contains(ofPrivate, person => person.Id == _guest.Id);
        Assert.Contains(ofPrivate, person => person.Id == _lina.Id);
        Assert.Contains(ofPrivate, person => person.Id == _workspace.Admin.Id);
        Assert.DoesNotContain(ofPrivate, person => person.Id == _omar.Id);
        Assert.Contains(ofPublic, person => person.Id == _omar.Id);
    }

    [Fact]
    public async Task Role_changes_are_in_the_Project_activity()
    {
        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));
        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await GiveAsync(_mona, (_public, _omar.Id, "QA"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Roles(_mona).RemoveRoleAsync(_public, _omar.Id, Ct);
        await Roles(_mona).RemoveRoleAsync(_public, _omar.Id, Ct);

        Assert.Equal([("QA", null), ("Designer", "QA"), (null, "Designer")], await RoleChangesAsync(_public, _omar));
        Assert.Empty((await OverviewAsync(_mona, _public)).Roles);
    }

    [Fact]
    public async Task A_role_drops_off_when_its_person_is_no_longer_a_Project_member()
    {
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _private, PersonId = _omar.Id }, Ct);
        await GiveAsync(_mona, (_private, _omar.Id, "Designer"));

        await _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = _private, PersonId = _omar.Id }, Ct);

        await AssertDroppedAsync(_private, _omar);
    }

    [Fact]
    public async Task A_role_drops_off_when_its_project_turns_Private()
    {
        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));
        await GiveAsync(_mona, (_public, _mona.Id, "Producer"));

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _public, Visibility = ItemVisibility.Private, Losses = new StandingLossAnswer { ListedPersonIds = [_omar.Id] } }, Ct);

        await AssertDroppedAsync(_public, _omar);
        Assert.Equal(_mona.Id, Assert.Single((await OverviewAsync(_mona, _public)).Roles).Person.Id);
    }

    [Fact]
    public async Task A_role_drops_off_when_a_Departure_or_a_change_of_role_takes_the_right_to_read()
    {
        TestWorkspace.Member nora = await _workspace.AddPersonToAsync("Nora Aziz", (_art, TeamRole.Member));
        await GiveAsync(_mona, (_private, nora.Id, "Designer"));
        await GiveAsync(_mona, (_private, _mona.Id, "Producer"));
        await GiveAsync(_mona, (_public, nora.Id, "Designer"));

        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = nora.Id, Role = TeamRole.Guest }, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);

        await AssertDroppedAsync(_private, nora);
        await AssertDroppedAsync(_private, _mona);
        Assert.Equal(nora.Id, Assert.Single((await OverviewAsync(_lina, _public)).Roles).Person.Id);
    }

    [Fact]
    public async Task A_role_drops_off_when_its_team_moves_away_from_the_person_s_lead()
    {
        await GiveAsync(_mona, (_private, _lina.Id, "Sponsor"));

        await _workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = _art, ParentId = null }, Ct);

        await AssertDroppedAsync(_private, _lina);
    }

    [Fact]
    public async Task A_deactivated_person_s_roles_drop_off_even_on_a_Public_project()
    {
        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        await AssertDroppedAsync(_public, _omar);
    }

    [Fact]
    public async Task A_role_given_while_its_person_stops_being_able_to_read_never_stays()
    {
        for (int round = 0; round < 10; round++)
        {
            TestWorkspace.Member nora = await _workspace.AddPersonToAsync($"Nora {round}", (_art, TeamRole.Member));

            await Task.WhenAll(
                GiveUnlessUnreadableAsync(nora.Id),
                _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = nora.Id, Role = TeamRole.Guest }, Ct));

            Assert.DoesNotContain((await OverviewAsync(_lina, _private)).Roles, role => role.Person.Id == nora.Id);
        }
    }

    [Fact]
    public async Task A_role_change_and_a_drop_off_reach_who_watches_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _public), signal.SignalAsync);

        await GiveAsync(_mona, (_public, _omar.Id, "Designer"));
        await signal.WaitAsync();

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);
        await signal.WaitAsync();
    }

    private async Task AssertDroppedAsync(long projectId, TestWorkspace.Member person)
    {
        Assert.DoesNotContain((await OverviewAsync(_workspace.Admin, projectId)).Roles, role => role.Person.Id == person.Id);
        Assert.Null((await RoleChangesAsync(projectId, person))[0].To);
    }

    private async Task<(string? From, string? To)[]> RoleChangesAsync(long projectId, TestWorkspace.Member person) =>
        (await Overviews(_workspace.Admin).GetActivityAsync(projectId, Ct))
        .Where(entry => entry.Kind == ProjectActivityKind.RoleChanged && entry.RolePerson!.Id == person.Id)
        .Select(entry => (entry.FromLabelOrName, entry.ToLabelOrName))
        .ToArray();

    private Task GiveAsync(TestWorkspace.Member by, (long ProjectId, long PersonId, string Label) role) =>
        Roles(by).SetRoleAsync(new ProjectRoleForm { ProjectId = role.ProjectId, PersonId = role.PersonId, Label = role.Label }, Ct);

    private async Task GiveUnlessUnreadableAsync(long personId)
    {
        try
        {
            await GiveAsync(_lina, (_private, personId, "Designer"));
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.ProjectRolePersonCannotRead)
        {
        }
    }

    private Task<ProjectOverview> OverviewAsync(TestWorkspace.Member member, long projectId) => Overviews(member).GetOverviewAsync(projectId, Ct);

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser);

    private IProjectRoleService Roles(TestWorkspace.Member member) => _workspace.Server.Api<IProjectRoleService>(member.Browser);
}
