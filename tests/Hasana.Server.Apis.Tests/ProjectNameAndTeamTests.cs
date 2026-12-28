using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectNameAndTeamTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _art;
    private long _engineering;
    private long _project;
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;

    private IProjectOverviewService Overviews => _workspace.Server.Api<IProjectOverviewService>(_lina.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _engineering, PersonId = _lina.Id, Role = TeamRole.Member }, Ct);
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_a_project_renames_it_and_its_activity_says_so_once()
    {
        await _mona.Projects.RenameAsync(new ProjectNameForm { ProjectId = _project, Name = " Summer release " }, Ct);
        await _lina.Projects.RenameAsync(new ProjectNameForm { ProjectId = _project, Name = "Summer release" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Projects.RenameAsync(new ProjectNameForm { ProjectId = _project, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProjectName, () => _mona.Projects.RenameAsync(new ProjectNameForm { ProjectId = _project, Name = " " }, Ct));
        Assert.Equal("Summer release", (await ReadAsync(_omar)).Name);
        ProjectActivityView entry = Assert.Single(await ActivityAsync(), entry => entry.Kind == ProjectActivityKind.Renamed);
        Assert.Equal(("Mona Al-Saud", "Spring release", "Summer release"), (entry.Actor.Name, entry.FromLabelOrName, entry.ToLabelOrName));
    }

    [Fact]
    public async Task A_project_goes_to_another_team_which_works_on_it_from_then_on()
    {
        await _lina.Projects.SetTeamAsync(ToEngineering(), Ct);
        await _lina.Projects.SetTeamAsync(ToEngineering(), Ct);

        ProjectDetail moved = await ReadAsync(_omar);
        Assert.Equal((_engineering, "Engineering", true), (moved.TeamId, moved.TeamName, moved.CanEdit));
        Assert.False((await ReadAsync(_mona)).CanEdit);
        ProjectActivityView entry = Assert.Single(await ActivityAsync(), entry => entry.Kind == ProjectActivityKind.TeamChanged);
        Assert.Equal(("Lina Farouk", "Art", "Engineering"), (entry.Actor.Name, entry.FromLabelOrName, entry.ToLabelOrName));
    }

    [Fact]
    public async Task An_owner_who_works_on_the_new_team_s_projects_stays_and_any_other_is_cleared()
    {
        long linas = await _lina.CreateProjectAsync("Linas", _art);

        await _lina.Projects.SetTeamAsync(ToEngineering(), Ct);
        await _lina.Projects.SetTeamAsync(new ProjectTeamForm { ProjectId = linas, TeamId = _engineering }, Ct);

        Assert.Null((await Overviews.GetOverviewAsync(_project, Ct)).Owner);
        Assert.Equal(_lina.Id, (await Overviews.GetOverviewAsync(linas, Ct)).Owner?.Id);
        ProjectActivityView cleared = Assert.Single(await ActivityAsync(), entry => entry.Kind == ProjectActivityKind.OwnerChanged);
        Assert.Equal(("Mona Al-Saud", null), (cleared.FromOwner?.Name, cleared.ToOwner?.Name));
    }

    [Fact]
    public async Task Only_someone_who_works_in_both_teams_moves_a_project_between_them()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _mona.Projects.SetTeamAsync(ToEngineering(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Projects.SetTeamAsync(ToEngineering(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _lina.Projects.SetTeamAsync(new ProjectTeamForm { ProjectId = _project, TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await _workspace.Server.Api<ITeamRemovalService>(_workspace.Admin.Browser).RetireAsync(_engineering, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => _lina.Projects.SetTeamAsync(ToEngineering(), Ct));

        Assert.Equal(_art, (await ReadAsync(_lina)).TeamId);
    }

    [Fact]
    public async Task A_form_that_sent_to_the_new_team_sends_to_the_project_s_own_Intake()
    {
        long form = await _workspace.Server.Api<IFormService>(_lina.Browser).CreateFormAsync(new NewFormForm { ProjectId = _project, Name = "Requests" }, Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Forms.Where(item => item.Id == form).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IntakeTeamId, _engineering), Ct);

        await _lina.Projects.SetTeamAsync(ToEngineering(), Ct);

        Assert.Null(await db.Forms.Where(item => item.Id == form).Select(item => item.IntakeTeamId).SingleAsync(Ct));
    }

    private ProjectTeamForm ToEngineering() => new() { ProjectId = _project, TeamId = _engineering };

    private Task<ProjectDetail> ReadAsync(TestWorkspace.Member member) => member.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);

    private Task<IReadOnlyList<ProjectActivityView>> ActivityAsync() => Overviews.GetActivityAsync(_project, Ct);
}
