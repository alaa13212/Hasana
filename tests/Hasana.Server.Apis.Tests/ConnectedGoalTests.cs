using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The goals shown on projects and portfolios: Lina leads Art, and Omar belongs to no team. Launches, a portfolio of Art, lists the project Release and nests the portfolio
///     Spring; Growth is a goal of Art.
/// </summary>
public sealed class ConnectedGoalTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _release;
    private long _launches;
    private long _spring;
    private long _growth;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _release = await _lina.CreateProjectAsync("Release", _art);
        _launches = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
        _spring = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Spring", TeamId = _art }, Ct);
        await Portfolios(_lina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [_release], AddedPortfolioIds = [_spring] }, Ct);
        _growth = await MakeAsync("Growth");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_Overview_and_a_portfolios_page_show_the_goals_connected_to_them_with_status_and_progress()
    {
        long idle = await MakeAsync("Idle");
        await ConnectAsync(_growth, Project(_release));
        await ConnectAsync(idle, Project(_release));
        await ConnectAsync(_growth, Portfolio(_launches));
        await MeasureAsync();
        await ReachValueAsync(30);
        await PostAsync(GoalStatus.AtRisk);

        IReadOnlyList<GoalRow> onProject = (await OverviewAsync(_omar)).Goals;

        Assert.Equal([("Growth", GoalStatus.AtRisk, 30m), ("Idle", null, null)], onProject.Select(row => (row.Goal.Name, row.Goal.Status, row.Standing?.Current)));
        GoalRow onPortfolio = Assert.Single((await PortfolioAsync(_omar)).Goals);
        Assert.Equal((_growth, GoalStatus.AtRisk, 30m), (onPortfolio.Goal.Id, onPortfolio.Goal.Status, onPortfolio.Standing!.Current));
    }

    [Fact]
    public async Task A_portfolios_rows_name_the_goals_of_each_project_and_nested_portfolio()
    {
        long wide = await MakeAsync("Wide");
        await ConnectAsync(_growth, Project(_release));
        await ConnectAsync(wide, Portfolio(_spring));
        await ConnectAsync(wide, Project(_release));

        PortfolioDetail launches = await PortfolioAsync(_omar);

        Assert.Equal(["Growth", "Wide"], Assert.Single(launches.Projects).Goals.Select(goal => goal.Name));
        Assert.Equal(["Wide"], Assert.Single(launches.Portfolios).Goals.Select(goal => goal.Name));
        Assert.Empty(launches.Goals);
        Assert.DoesNotContain(PortfolioColumn.Goals, launches.Columns);
        await Portfolios(_lina).SetColumnShownAsync(new PortfolioColumnForm { PortfolioId = _launches, Column = PortfolioColumn.Goals, IsShown = true }, Ct);
        Assert.Equal(PortfolioColumn.Goals, (await PortfolioAsync(_omar)).Columns[^1]);
    }

    [Fact]
    public async Task A_goal_the_reader_may_not_read_or_that_is_deleted_shows_nowhere()
    {
        await ConnectAsync(_growth, Project(_release));
        await ConnectAsync(_growth, Portfolio(_launches));
        await Goals().SetVisibilityAsync(new GoalVisibilityForm { GoalId = _growth, Visibility = ItemVisibility.Private }, Ct);

        Assert.Equal((0, 0, 0), await CountsAsync(_omar));
        Assert.Equal((1, 1, 1), await CountsAsync(_lina));
        await Goals().DeleteAsync(_growth, Ct);
        Assert.Equal((0, 0, 0), await CountsAsync(_lina));
    }

    [Fact]
    public async Task A_project_and_the_portfolios_showing_it_hear_of_changes_to_their_goals_and_to_those_under_them()
    {
        long installs = await MakeAsync("Installs");
        LiveItem[] showing = [new(LiveItemKind.Project, _release), new(LiveItemKind.Portfolio, _launches), LiveItem.GoalList];

        await AssertReachesAsync(showing, () => ConnectAsync(_growth, Project(_release)));
        await AssertReachesAsync(showing, () => ConnectAsync(_growth, new GoalItem(GoalItemKind.Goal, installs)));
        await AssertReachesAsync(showing, MeasureAsync);
        await AssertReachesAsync(showing, () => ReachValueAsync(10));
        await AssertReachesAsync(showing, () => PostAsync(GoalStatus.OnTrack));
        await AssertReachesAsync(showing, () => Goals().RenameAsync(new GoalNameForm { GoalId = installs, Name = "More installs" }, Ct));
        await AssertReachesAsync(showing, () => Goals().SetVisibilityAsync(new GoalVisibilityForm { GoalId = _growth, Visibility = ItemVisibility.Private }, Ct));
        await AssertReachesAsync(showing, () => Goals().SetVisibilityAsync(new GoalVisibilityForm { GoalId = _growth }, Ct));
        await AssertReachesAsync(showing, () => DisconnectAsync(Project(_release)));
        LiveItem[] nesting = [new(LiveItemKind.Portfolio, _spring), new(LiveItemKind.Portfolio, _launches)];
        await AssertReachesAsync(nesting, () => ConnectAsync(_growth, Portfolio(_spring)));
        await AssertReachesAsync(nesting, () => ReachValueAsync(20));
        await AssertReachesAsync(nesting, () => DisconnectAsync(Portfolio(_spring)));
        await ConnectAsync(_growth, Portfolio(_spring));
        await AssertReachesAsync(nesting, () => Goals().DeleteAsync(_growth, Ct));
    }

    private static GoalItem Project(long id) => new(GoalItemKind.Project, id);

    private static GoalItem Portfolio(long id) => new(GoalItemKind.Portfolio, id);

    /// <summary>Fails unless <paramref name="change" /> reaches Omar on each of <paramref name="items" />.</summary>
    private async Task AssertReachesAsync(IReadOnlyList<LiveItem> items, Func<Task> change)
    {
        List<IAsyncDisposable> watches = new();
        List<ChangeSignal> signals = new();
        foreach (LiveItem item in items)
        {
            ChangeSignal signal = new();
            signals.Add(signal);
            watches.Add(await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(item, signal.SignalAsync));
        }

        await change();
        foreach (ChangeSignal signal in signals)
            await signal.WaitAsync();

        foreach (IAsyncDisposable watch in watches)
            await watch.DisposeAsync();
    }

    /// <summary>How many goals <paramref name="member" /> sees on the project's Overview, on the portfolio's page and in the project's row there.</summary>
    private async Task<(int OnProject, int OnPortfolio, int InRow)> CountsAsync(TestWorkspace.Member member)
    {
        PortfolioDetail portfolio = await PortfolioAsync(member);
        return ((await OverviewAsync(member)).Goals.Count, portfolio.Goals.Count, portfolio.Projects[0].Goals.Count);
    }

    private Task<ProjectOverview> OverviewAsync(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser).GetOverviewAsync(_release, Ct);

    private Task<PortfolioDetail> PortfolioAsync(TestWorkspace.Member member) => Portfolios(member).GetPortfolioAsync(_launches, Ct);

    private Task<long> MakeAsync(string name) =>
        Goals().CreateGoalAsync(new NewGoalForm { Name = name, TeamId = _art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) }, Ct);

    private Task ConnectAsync(long goalId, GoalItem item) => Connections().ConnectAsync(new GoalItemForm { GoalId = goalId, Kind = item.Kind, ItemId = item.Id }, Ct);

    /// <summary>Disconnects <paramref name="item" /> from Growth.</summary>
    private Task DisconnectAsync(GoalItem item) => Connections().DisconnectAsync(new GoalItemForm { GoalId = _growth, Kind = item.Kind, ItemId = item.Id }, Ct);

    /// <summary>Measures Growth by hand in percent.</summary>
    private Task MeasureAsync() => Progress().SetMeasureAsync(new GoalMeasureForm { GoalId = _growth, Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100 }, Ct);

    /// <summary>Sets how far Growth is.</summary>
    private Task ReachValueAsync(decimal number) => Progress().SetValueAsync(new GoalValueForm { GoalId = _growth, Line = 1, Number = number }, Ct);

    /// <summary>Posts a Status update of Growth.</summary>
    private Task PostAsync(GoalStatus status) =>
        _workspace.Server.Api<IGoalStatusUpdateService>(_lina.Browser).PostAsync(new NewGoalStatusUpdateForm { GoalId = _growth, Line = 1, Value = status, Title = "Now" }, Ct);

    private IGoalService Goals() => _workspace.Server.Api<IGoalService>(_lina.Browser);

    private IGoalConnectionService Connections() => _workspace.Server.Api<IGoalConnectionService>(_lina.Browser);

    private IGoalProgressService Progress() => _workspace.Server.Api<IGoalProgressService>(_lina.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member member) => _workspace.Server.Api<IPortfolioService>(member.Browser);
}
