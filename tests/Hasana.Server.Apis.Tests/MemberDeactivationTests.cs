using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Lina, who leads Art, adds Omar, who works in Studio and owns a project there, to what is hers as the workspace admin deactivates him.</summary>
public sealed class MemberDeactivationTests(PostgresContainer postgres) : IAsyncLifetime
{
    public static readonly TheoryData<Addition> ADDITIONS = new(Enum.GetValues<Addition>());

    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _project;
    private long _portfolio;
    private long _goal;
    private long _owned;

    private IPortfolioService Portfolios => _workspace.Server.Api<IPortfolioService>(_lina.Browser);

    private IProjectTemplateService Templates => _workspace.Server.Api<IProjectTemplateService>(_lina.Browser);

    private IGoalService Goals => _workspace.Server.Api<IGoalService>(_lina.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_studio, TeamRole.Member));
        _project = await _lina.CreateProjectAsync("Zeppelin", _art);
        _portfolio = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = _art }, Ct);
        _goal = await Goals.CreateGoalAsync(new NewGoalForm { Name = "Runway", TeamId = _art, Period = PERIOD }, Ct);
        _owned = await _omar.CreateProjectAsync("Atlas", _studio);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [MemberData(nameof(ADDITIONS))]
    public async Task Adding_someone_who_was_deactivated_just_before_adds_nobody(Addition addition)
    {
        Assert.Equal((null, Refusal.UnknownPerson), await _workspace.Server.InTurnAsync(OmarHeld(), (DeactivateAsync, () => AddAsync(addition))));

        Assert.Equal(0, await CountAddedAsync());
    }

    [Theory]
    [MemberData(nameof(ADDITIONS))]
    public async Task Someone_added_just_before_they_are_deactivated_stays_added(Addition addition)
    {
        Assert.Equal((null, null), await _workspace.Server.InTurnAsync(OmarHeld(), (() => AddAsync(addition), DeactivateAsync)));

        Assert.Equal(1, await CountAddedAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Taking_someone_away_does_not_hold_them_while_it_waits_for_a_project_they_own(bool isLeavingTeam)
    {
        RivalChange adding = new($"SELECT 1 FROM projects WHERE id = {_owned} FOR NO KEY UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {_omar.Id} FOR SHARE NOWAIT", Ct));

        await adding.GoFirstAsync(_workspace.Server, isLeavingTeam ? () => _workspace.Admin.Teams.RemoveMemberAsync(_studio, _omar.Id, Ct) : DeactivateAsync);

        Assert.Null((await _workspace.Server.Api<IProjectOverviewService>(_workspace.Admin.Browser).GetOverviewAsync(_owned, Ct)).Owner);
    }

    [Fact]
    public async Task Adding_a_Goal_member_does_not_hold_the_goal_while_it_waits_for_the_person()
    {
        RivalChange deactivating = new(OmarHeld(), db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE id = {_goal} FOR NO KEY UPDATE NOWAIT", Ct));

        await deactivating.GoFirstAsync(_workspace.Server, () => AddAsync(Addition.Goal));

        Assert.Equal(1, await CountAddedAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_from_a_template_gets_the_members_who_are_active_once_a_deactivation_is_over(bool isDeactivatedFirst)
    {
        long template = await AddTemplateAsync();
        ProjectFromTemplate? made = null;
        Func<Task> make = async () => made = await UseAsync(template);

        Assert.Equal((null, null), await _workspace.Server.InTurnAsync(OmarHeld(), isDeactivatedFirst ? (DeactivateAsync, make) : (make, DeactivateAsync)));

        Assert.Equal(isDeactivatedFirst ? ["Omar Salem"] : [], made!.LeftOutMembers);
        Assert.Equal(isDeactivatedFirst ? 0 : 1, await CountAddedAsync());
    }

    [Fact]
    public async Task Using_a_template_does_not_hold_its_people_while_it_waits_for_its_portfolio()
    {
        long template = await AddTemplateAsync();
        RivalChange adding = new($"SELECT 1 FROM portfolios WHERE id = {_portfolio} FOR NO KEY UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id IN ({_lina.Id}, {_omar.Id}) FOR SHARE NOWAIT", Ct));

        await adding.GoFirstAsync(_workspace.Server, () => UseAsync(template));

        Assert.Equal(1, await CountAddedAsync());
    }

    [Theory]
    [InlineData(Addition.NewProject)]
    [InlineData(Addition.NewPortfolio)]
    [InlineData(Addition.NewGoal)]
    public async Task Making_something_with_members_holds_its_team_before_it_waits_for_them(Addition addition)
    {
        RivalChange deactivating = new(OmarHeld(), async db =>
            Assert.Empty(await db.Database.SqlQuery<long>($"SELECT id FROM teams WHERE id = {_art} FOR UPDATE SKIP LOCKED").ToListAsync(Ct)));

        await deactivating.GoFirstAsync(_workspace.Server, () => AddAsync(addition));

        Assert.Equal(1, await CountAddedAsync());
    }

    private FormattableString OmarHeld() => $"SELECT 1 FROM people WHERE id = {_omar.Id} FOR NO KEY UPDATE";

    private Task DeactivateAsync() => _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

    /// <summary>Has Lina make a project template of Art with Omar as its member and her portfolio.</summary>
    private async Task<long> AddTemplateAsync()
    {
        long id = await Templates.CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = _art }, Ct);
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates.GetTemplateAsync(id, Ct));
        form.MemberIds = [_omar.Id];
        form.PortfolioIds = [_portfolio];
        await Templates.ChangeTemplateAsync(form, Ct);
        return id;
    }

    private Task<ProjectFromTemplate> UseAsync(long templateId) =>
        Templates.CreateProjectAsync(new ProjectFromTemplateForm { TemplateId = templateId, Name = "Autumn", TeamId = _art, OwnerId = _lina.Id }, Ct);

    private async Task AddAsync(Addition addition) => await (addition switch
    {
        Addition.Project => _lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = _omar.Id }, Ct),
        Addition.NewProject => _lina.Projects.CreateProjectAsync(new NewProjectForm { Name = "Airship", TeamId = _art, MemberIds = [_omar.Id] }, Ct),
        Addition.Portfolio => Portfolios.AddMemberAsync(new PortfolioMemberForm { PortfolioId = _portfolio, PersonId = _omar.Id }, Ct),
        Addition.NewPortfolio => Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Wall", TeamId = _art, MemberIds = [_omar.Id] }, Ct),
        Addition.Goal => Goals.AddMemberAsync(new GoalMemberForm { GoalId = _goal, PersonId = _omar.Id }, Ct),
        Addition.NewGoal => Goals.CreateGoalAsync(new NewGoalForm { Name = "Lift", TeamId = _art, Period = PERIOD, MemberIds = [_omar.Id] }, Ct),
        Addition.Team => _lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _omar.Id, Role = TeamRole.Member }, Ct),
        Addition.Dispatcher => _lina.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, DispatcherIds = [_omar.Id] }, Ct),
        _ => throw new ArgumentOutOfRangeException(nameof(addition), addition, null),
    });

    /// <summary>How many of Lina's projects, portfolios, goals and teams Omar was added to.</summary>
    private async Task<int> CountAddedAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.ProjectMembers.CountAsync(member => member.PersonId == _omar.Id, Ct)
               + await db.PortfolioMembers.CountAsync(member => member.PersonId == _omar.Id, Ct)
               + await db.GoalMembers.CountAsync(member => member.PersonId == _omar.Id, Ct)
               + await db.TeamMemberships.CountAsync(membership => membership.PersonId == _omar.Id && membership.TeamId == _art, Ct);
    }

    /// <summary>A way to add someone.</summary>
    public enum Addition
    {
        Project,
        NewProject,
        Portfolio,
        NewPortfolio,
        Goal,
        NewGoal,
        Team,
        Dispatcher,
    }
}
