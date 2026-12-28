using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectOwnerTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _studio;
    private long _art;
    private long _project;
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_studio, TeamRole.Dispatcher));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_creator_is_the_owner_and_whoever_works_on_the_team_names_another_or_nobody()
    {
        Assert.Equal(_mona.Id, await OwnerAsync(_project));

        await NameAsync(_lina, (_project, _sami.Id));
        Assert.Equal(_sami.Id, await OwnerAsync(_project));

        await NameAsync(_mona, (_project, null));
        Assert.Null(await OwnerAsync(_project));
    }

    [Fact]
    public async Task Only_those_who_work_on_the_team_s_projects_name_and_are_named()
    {
        IReadOnlyList<PersonSummary> candidates = await _mona.Projects.GetOwnerCandidatesAsync(_project, Ct);

        Assert.Equal([_lina.Id, _mona.Id, _sami.Id], candidates.Select(person => person.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectOwnerNotInTeam, () => NameAsync(_mona, (_project, _guest.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectOwnerNotInTeam, () => NameAsync(_mona, (_project, _omar.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => NameAsync(_mona, (_project, TestWorkspace.UNKNOWN_ID)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => NameAsync(_guest, (_project, _mona.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _guest.Projects.GetOwnerCandidatesAsync(_project, Ct));
        Assert.Equal(_mona.Id, await OwnerAsync(_project));
    }

    [Fact]
    public async Task A_newly_named_owner_is_told_once_in_Activity_and_nobody_of_naming_themselves()
    {
        await NameAsync(_lina, (_project, _sami.Id));
        await NameAsync(_lina, (_project, _sami.Id));
        await NameAsync(_lina, (_project, _lina.Id));

        InboxItemView told = Assert.Single(await ActivityAsync(_sami));
        Assert.Equal((NoticeKind.NamedProjectOwner, _project), (told.Kind, told.ProjectId));
        Assert.Contains("Spring release", told.Text);
        Assert.Empty(await ActivityAsync(_lina));
    }

    [Fact]
    public async Task Someone_added_as_a_Project_member_is_told_once_whether_added_later_or_with_the_project()
    {
        long secret = await _mona.Projects.CreateProjectAsync(new NewProjectForm { Name = "Secret", TeamId = _art, Visibility = ItemVisibility.Private, MemberIds = [_omar.Id] }, Ct);
        ProjectMemberForm form = new() { ProjectId = secret, PersonId = _guest.Id };
        await _mona.Projects.AddMemberAsync(form, Ct);
        await _mona.Projects.AddMemberAsync(form, Ct);

        Assert.Equal((NoticeKind.AddedToProject, secret), Only(await ActivityAsync(_omar)));
        Assert.Equal((NoticeKind.AddedToProject, secret), Only(await ActivityAsync(_guest)));
        Assert.Empty(await ActivityAsync(_mona));
    }

    [Fact]
    public async Task Owner_changes_are_in_the_Project_activity_with_who_came_before_and_after()
    {
        await NameAsync(_lina, (_project, _sami.Id));
        await NameAsync(_lina, (_project, _sami.Id));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await NameAsync(_mona, (_project, null));

        List<ProjectActivityView> activity = (await ActivityOfAsync(_project)).Where(entry => entry.Kind == ProjectActivityKind.OwnerChanged).ToList();

        Assert.Equal(
            [("Mona Al-Saud", "Sami Nasser", null), ("Lina Farouk", "Mona Al-Saud", "Sami Nasser")],
            activity.Select(entry => (entry.Actor.Name, entry.FromOwner?.Name, entry.ToOwner?.Name)));
    }

    [Fact]
    public async Task An_owner_who_leaves_the_team_is_cleared_and_one_who_still_works_on_it_from_above_is_kept()
    {
        long samis = await _sami.CreateProjectAsync("Samis", _art);
        long linas = await _lina.CreateProjectAsync("Linas", _art);
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _mona.Id, Role = TeamRole.Lead }, Ct);

        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);
        Assert.Equal(_mona.Id, await OwnerAsync(_project));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _workspace.Admin.Teams.RemoveMemberAsync(_studio, _sami.Id, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_studio, _mona.Id, Ct);

        Assert.Null(await OwnerAsync(samis));
        Assert.Null(await OwnerAsync(_project));
        Assert.Equal(_lina.Id, await OwnerAsync(linas));
        ProjectActivityView cleared = Assert.Single(await ActivityOfAsync(_project), entry => entry.Kind == ProjectActivityKind.OwnerChanged);
        Assert.Equal(("Mona Al-Saud", null), (cleared.FromOwner?.Name, cleared.ToOwner?.Name));
    }

    [Fact]
    public async Task A_change_of_role_keeps_the_owner_and_deactivation_clears_it()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _mona.Id, Role = TeamRole.Guest }, Ct);
        Assert.Equal(_mona.Id, await OwnerAsync(_project));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);

        Assert.Null(await OwnerAsync(_project));
    }

    [Fact]
    public async Task A_Departure_with_nobody_signed_in_clears_the_owner_and_their_role_as_Hasana_s_change()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _workspace.Server.Api<IProjectRoleService>(_mona.Browser).SetRoleAsync(new ProjectRoleForm { ProjectId = secret, PersonId = _mona.Id, Label = "Producer" }, Ct);
        await using (AsyncServiceScope job = _workspace.Server.Services.CreateAsyncScope())
        {
            HasanaDbContext db = job.ServiceProvider.GetRequiredService<HasanaDbContext>();
            await job.ServiceProvider.GetRequiredService<IWorkChanges>().ChangeTogetherAsync(async () =>
            {
                db.TeamMemberships.Remove(await db.TeamMemberships.SingleAsync(seat => seat.TeamId == _art && seat.PersonId == _mona.Id, Ct));
                await db.SaveChangesAsync(Ct);
            }, Ct);
        }

        Assert.Null(await OwnerAsync(secret));
        ProjectActivityView[] left = (await ActivityOfAsync(secret)).Where(entry => entry.FromOwner is not null || entry.FromLabelOrName is not null).ToArray();
        Assert.Equal([ProjectActivityKind.OwnerChanged, ProjectActivityKind.RoleChanged], left.Select(entry => entry.Kind).Order());
        Assert.All(left, entry => Assert.Equal(new ActorSummary(null, "Hasana", ActorKind.Hasana), entry.Actor));
    }

    [Fact]
    public async Task Naming_an_owner_while_they_leave_never_leaves_them_owner()
    {
        for (int round = 0; round < 10; round++)
        {
            TestWorkspace.Member nora = await _workspace.AddPersonToAsync($"Nora {round}", (_art, TeamRole.Member));

            await Task.WhenAll(
                NameUnlessGoneAsync(_project, nora.Id),
                _workspace.Admin.Teams.RemoveMemberAsync(_art, nora.Id, Ct));

            Assert.NotEqual(nora.Id, await OwnerAsync(_project));
        }
    }

    private static (NoticeKind, long?) Only(IReadOnlyList<InboxItemView> items)
    {
        InboxItemView only = Assert.Single(items);
        return (only.Kind, only.ProjectId);
    }

    private static Task NameAsync(TestWorkspace.Member by, (long ProjectId, long? PersonId) naming) =>
        by.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = naming.ProjectId, PersonId = naming.PersonId }, Ct);

    private async Task NameUnlessGoneAsync(long projectId, long personId)
    {
        try
        {
            await NameAsync(_lina, (projectId, personId));
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.ProjectOwnerNotInTeam)
        {
        }
    }

    private async Task<long?> OwnerAsync(long projectId) => (await Overviews(_lina).GetOverviewAsync(projectId, Ct)).Owner?.Id;

    private Task<IReadOnlyList<ProjectActivityView>> ActivityOfAsync(long projectId) => Overviews(_lina).GetActivityAsync(projectId, Ct);

    private Task<IReadOnlyList<InboxItemView>> ActivityAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser);
}
