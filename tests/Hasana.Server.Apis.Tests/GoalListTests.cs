using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The lists of goals: Lina leads Art and owns its goals, Huda leads Air, and Omar belongs to no team. Growth, of Art and for 2027, has the sub-goals Installs, of Art and for the
///     first quarter, and Air first, of Air; Installs has the sub-goal Android, of Art.
/// </summary>
public sealed class GoalListTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalYear YEAR = new(new DateOnly(2027, 1, 1));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _growth;
    private long _installs;
    private long _airFirst;
    private long _android;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        long air = await _workspace.CreateTeamAsync("Air", studio);
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (air, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _growth = await MakeAsync(_lina, new NewGoalForm { Name = "Growth", TeamId = _art, Period = YEAR.PeriodOf(GoalPeriodKind.Year, 1) });
        _installs = await MakeAsync(_lina, new NewGoalForm { Name = "Installs", TeamId = _art, Period = YEAR.PeriodOf(GoalPeriodKind.Quarter, 1) });
        _airFirst = await MakeAsync(_huda, new NewGoalForm { Name = "Air first", TeamId = air, Period = YEAR.PeriodOf(GoalPeriodKind.Half, 1) });
        _android = await MakeAsync(_lina, new NewGoalForm { Name = "Android", TeamId = _art, Period = YEAR.PeriodOf(GoalPeriodKind.Quarter, 1) });
        await NestAsync((_growth, _installs));
        await NestAsync((_growth, _airFirst));
        await NestAsync((_installs, _android));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_list_holds_its_top_goals_and_the_sub_goals_of_those_folded_open()
    {
        GoalList closed = await ReadAsync(_omar, OfArt());
        GoalListRow top = Assert.Single(closed.Goals);
        Assert.Equal((_growth, 2, 2), (top.Goal.Id, top.SubgoalCount, top.ListedSubgoalCount));
        Assert.Empty(closed.Opened);

        GoalList opened = await ReadAsync(_omar, new GoalsQuery { Scope = GoalScope.Team, TeamId = _art, OpenedIds = [_growth, _installs, TestWorkspace.UNKNOWN_ID] });

        Assert.Equal([_growth], IdsOf(opened.Goals));
        Assert.Equal([_installs, _airFirst], IdsOf(opened.SubgoalsOf(_growth)));
        Assert.Equal([_android], IdsOf(opened.SubgoalsOf(_installs)));
        Assert.Empty(opened.SubgoalsOf(_airFirst));
        Assert.Equal([1, 0], opened.SubgoalsOf(_growth).Select(row => row.SubgoalCount));
    }

    [Fact]
    public async Task A_list_asked_unfolded_holds_every_goal_under_its_top_goals_as_the_filters_leave_them()
    {
        GoalsQuery query = OfArt();
        query.IsUnfolded = true;

        GoalList list = await ReadAsync(_omar, query);

        Assert.Equal([_growth], IdsOf(list.Goals));
        Assert.Equal([_installs, _airFirst], IdsOf(list.SubgoalsOf(_growth)));
        Assert.Equal([_android], IdsOf(list.SubgoalsOf(_installs)));
        Assert.False(list.IsOpened(_airFirst));
        Assert.Equal(list.Total, list.Goals.Count + list.Opened.Sum(opened => opened.Subgoals.Count));
        await CloseAsync(_android);
        Assert.Equal([_growth], (await ReadAsync(_omar, query)).Opened.Select(opened => opened.GoalId));
        query.OpenedIds = Enumerable.Range(1, GoalsQuery.MAX_OPENED - 1).Select(number => TestWorkspace.UNKNOWN_ID + number).ToArray();
        query.IsClosedShown = true;
        Assert.Equal([_growth], (await ReadAsync(_omar, query)).Opened.Select(opened => opened.GoalId));
    }

    [Fact]
    public async Task Each_goal_says_how_far_it_is_whatever_is_folded()
    {
        await Progress(_lina).SetMeasureAsync(new GoalMeasureForm { GoalId = _installs, Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100 }, Ct);
        await Progress(_lina).SetValueAsync(new GoalValueForm { GoalId = _installs, Line = 1, Number = 40 }, Ct);
        await Progress(_lina).SetMeasureAsync(new GoalMeasureForm { GoalId = _growth, Kind = GoalMeasureKind.SubgoalAverage }, Ct);

        GoalList list = await ReadAsync(_omar, new GoalsQuery { Scope = GoalScope.Team, TeamId = _art, OpenedIds = [_growth] });

        Assert.Equal(40, Assert.Single(list.Goals).Standing!.Current);
        GoalListRow installs = list.SubgoalsOf(_growth).Single(row => row.Goal.Id == _installs);
        Assert.Equal(1, installs.Line);
        Assert.Equal([40m, null], list.SubgoalsOf(_growth).Select(row => row.Standing?.Current));
    }

    [Fact]
    public async Task A_match_whose_parent_is_not_in_the_list_shows_at_the_top_and_a_goal_folds_open_on_matches_alone()
    {
        GoalsQuery firstQuarter = OfArt();
        (firstQuarter.Periods, firstQuarter.OpenedIds) = ([GoalPeriodDates.From(YEAR.PeriodOf(GoalPeriodKind.Quarter, 1))], [_installs]);
        GoalList filtered = await ReadAsync(_omar, firstQuarter);
        Assert.Equal([_installs], IdsOf(filtered.Goals));
        Assert.Equal([_android], IdsOf(filtered.SubgoalsOf(_installs)));

        await Goals(_lina).SetOwnerAsync(new GoalOwnerForm { GoalId = _growth }, Ct);
        Assert.Equal([_installs], IdsOf((await ReadAsync(_lina, new GoalsQuery { Scope = GoalScope.Mine })).Goals));
        GoalsQuery ofLina = OfArt();
        ofLina.OwnerIds = [_lina.Id];
        Assert.Equal([_installs], IdsOf((await ReadAsync(_omar, ofLina)).Goals));

        await CloseAsync(_growth);
        await CloseAsync(_android);
        GoalList left = await ReadAsync(_omar, OfArt());
        Assert.Equal([_installs, _airFirst], IdsOf(left.Goals));
        GoalListRow open = left.Goals[0];
        Assert.Equal((_installs, 1, 0), (open.Goal.Id, open.SubgoalCount, open.ListedSubgoalCount));
        GoalsQuery all = OfArt();
        all.IsClosedShown = true;
        Assert.Equal([_growth], IdsOf((await ReadAsync(_omar, all)).Goals));
    }

    [Fact]
    public async Task Goals_are_narrowed_by_their_status_overdue_and_none_among_them()
    {
        DateOnly today = (await Goals(_lina).GetChoicesAsync(Ct)).Calendar.Today;
        long late = await MakeAsync(_lina, new NewGoalForm { Name = "Late", TeamId = _art, Period = GoalPeriod.Between(today.AddDays(-9), today.AddDays(-1)) });
        long lateButClosed = await MakeAsync(_lina, new NewGoalForm { Name = "Late but closed", TeamId = _art, Period = GoalPeriod.Between(today.AddDays(-9), today.AddDays(-1)) });
        await PostAsync((late, GoalStatus.OnTrack));
        await PostAsync((late, GoalStatus.AtRisk));
        await PostAsync((_growth, GoalStatus.OnTrack));
        await CloseAsync(lateButClosed);

        Assert.Equal([late], await WithStatusAsync(GoalStatusFilter.Overdue));
        Assert.Equal([late], await WithStatusAsync(GoalStatusFilter.AtRisk));
        Assert.Equal([_growth], await WithStatusAsync(GoalStatusFilter.OnTrack));
        Assert.Equal([_installs, _airFirst], await WithStatusAsync(GoalStatusFilter.NoStatus));
        Assert.Equal([lateButClosed], await WithStatusAsync(GoalStatusFilter.Achieved));
        Assert.Empty(await WithStatusAsync(GoalStatusFilter.OffTrack));
        Assert.Equal(new[] { late, _growth, lateButClosed }.Order(), (await WithStatusAsync(GoalStatusFilter.Overdue, GoalStatusFilter.OnTrack, GoalStatusFilter.Achieved)).Order());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdateValue, () => ReadAsync(_omar, new GoalsQuery { Statuses = [GoalStatusFilter.OnTrack, (GoalStatusFilter)99] }));
    }

    [Fact]
    public async Task Any_of_several_periods_and_owners_narrow_the_list_no_owner_among_them()
    {
        await Goals(_lina).SetOwnerAsync(new GoalOwnerForm { GoalId = _android }, Ct);
        GoalsQuery query = OfArt();
        query.OwnerIds = [null, _huda.Id];
        Assert.Equal(new[] { _android, _airFirst }.Order(), IdsOf((await ReadAsync(_omar, query)).Goals).Order());

        query.Periods = [GoalPeriodDates.From(YEAR.PeriodOf(GoalPeriodKind.Half, 1)), GoalPeriodDates.From(YEAR.PeriodOf(GoalPeriodKind.Year, 1))];
        Assert.Equal([_airFirst], IdsOf((await ReadAsync(_omar, query)).Goals));
    }

    [Fact]
    public async Task A_list_counts_how_its_goals_are_going_whatever_status_it_is_narrowed_to()
    {
        await PostAsync((_growth, GoalStatus.OnTrack));
        await PostAsync((_android, GoalStatus.AtRisk));
        await PostAsync((_installs, GoalStatus.AtRisk));
        GoalsQuery query = OfArt();
        query.Statuses = [GoalStatusFilter.OnTrack];

        GoalList list = await ReadAsync(_omar, query);

        Assert.Equal((1, 2, 1, 0, 4), (list.CountOf(GoalStatusFilter.OnTrack), list.CountOf(GoalStatusFilter.AtRisk), list.CountOf(GoalStatusFilter.NoStatus), list.CountOf(GoalStatusFilter.OffTrack), list.Total));
        query.OwnerIds = [_huda.Id];
        Assert.Equal([new GoalStatusCount(GoalStatusFilter.NoStatus, 1)], (await ReadAsync(_omar, query)).Counts);
    }

    [Fact]
    public async Task Each_goal_says_whether_the_reader_may_change_it()
    {
        GoalsQuery query = OfArt();
        query.OpenedIds = [_growth];

        GoalList ofLina = await ReadAsync(_lina, query);
        GoalList ofOmar = await ReadAsync(_omar, query);

        Assert.True(Assert.Single(ofLina.Goals).CanEdit);
        Assert.Equal([(_installs, true), (_airFirst, false)], ofLina.SubgoalsOf(_growth).Select(row => (row.Goal.Id, row.CanEdit)));
        Assert.DoesNotContain(ofOmar.Goals.Concat(ofOmar.SubgoalsOf(_growth)), row => row.CanEdit);
    }

    [Fact]
    public async Task A_list_offers_the_periods_and_owners_of_the_goals_it_could_show_closed_ones_included()
    {
        await CloseAsync(_growth);

        GoalList list = await ReadAsync(_omar, OfArt());

        Assert.Equal([YEAR.PeriodOf(GoalPeriodKind.Quarter, 1), YEAR.PeriodOf(GoalPeriodKind.Half, 1), YEAR.PeriodOf(GoalPeriodKind.Year, 1)], list.Periods);
        Assert.Equal([_huda.Id, _lina.Id], list.Owners.Select(owner => owner.Id));
        Assert.True(list.HasGoals);
        GoalList mine = await ReadAsync(_omar, new GoalsQuery { Scope = GoalScope.Mine });
        Assert.Equal((0, 0, false), (mine.Periods.Count, mine.Owners.Count, mine.HasGoals));
    }

    [Fact]
    public async Task Filters_find_the_sub_goals_of_other_teams_that_the_list_folds_open()
    {
        long whole = await MakeAsync(_workspace.Admin, new NewGoalForm { Name = "Whole", Period = YEAR.PeriodOf(GoalPeriodKind.Year, 1) });
        await Connections(_workspace.Admin).ConnectAsync(new GoalItemForm { GoalId = whole, Kind = GoalItemKind.Goal, ItemId = _installs }, Ct);
        await PostAsync((_android, GoalStatus.AtRisk));

        GoalsQuery atRisk = new() { Statuses = [GoalStatusFilter.AtRisk], OwnerIds = [_lina.Id] };
        Assert.Equal([_android], IdsOf((await ReadAsync(_omar, atRisk)).Goals));
        GoalsQuery ofHuda = OfArt();
        ofHuda.OwnerIds = [_huda.Id];
        Assert.Equal([_airFirst], IdsOf((await ReadAsync(_omar, ofHuda)).Goals));
        GoalList unfiltered = await ReadAsync(_omar, new GoalsQuery());
        Assert.Contains(whole, IdsOf(unfiltered.Goals));
        Assert.DoesNotContain(_installs, IdsOf(unfiltered.Goals));
        Assert.DoesNotContain(_android, IdsOf(unfiltered.Goals));
        Assert.Contains(_lina.Id, unfiltered.Owners.Select(owner => owner.Id));

        await Goals(_lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _installs, Visibility = ItemVisibility.Private }, Ct);
        Assert.Empty((await ReadAsync(_omar, atRisk)).Goals);
        Assert.DoesNotContain(_lina.Id, (await ReadAsync(_omar, new GoalsQuery())).Owners.Select(owner => owner.Id));
        Assert.Equal([_android], IdsOf((await ReadAsync(_lina, atRisk)).Goals));
    }

    [Fact]
    public async Task Only_goals_folded_open_that_stand_in_the_list_are_read_and_no_more_than_the_most()
    {
        GoalsQuery query = OfArt();
        query.OpenedIds = [_installs];
        Assert.Empty((await ReadAsync(_omar, query)).Opened);

        query.OpenedIds = [_installs, _growth, _airFirst];
        Assert.Equal(new[] { _growth, _installs, _airFirst }.Order(), (await ReadAsync(_omar, query)).Opened.Select(opened => opened.GoalId).Order());

        long[] gone = Enumerable.Range(1, GoalsQuery.MAX_OPENED).Select(number => TestWorkspace.UNKNOWN_ID + number).ToArray();
        query.OpenedIds = [.. gone, _growth];
        Assert.Empty((await ReadAsync(_omar, query)).Opened);
        query.OpenedIds = [_growth, .. gone];
        Assert.Equal([_growth], (await ReadAsync(_omar, query)).Opened.Select(opened => opened.GoalId));
    }

    [Fact]
    public async Task The_owner_the_list_is_narrowed_to_stays_among_its_owners_and_tells_nothing_of_a_goal_the_reader_may_not_read()
    {
        await Goals(_huda).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _airFirst, Visibility = ItemVisibility.Private }, Ct);
        GoalsQuery ofHuda = OfArt();
        ofHuda.OwnerIds = [_huda.Id];

        GoalList list = await ReadAsync(_omar, ofHuda);

        Assert.Empty(list.Goals);
        Assert.Equal([_huda.Id, _lina.Id], list.Owners.Select(owner => owner.Id));
        Assert.DoesNotContain(YEAR.PeriodOf(GoalPeriodKind.Half, 1), list.Periods);
        ofHuda.OwnerIds = [_omar.Id];
        Assert.Equal([_lina.Id, _omar.Id], (await ReadAsync(_omar, ofHuda)).Owners.Select(owner => owner.Id));
        Assert.Equal([_lina.Id], (await ReadAsync(_omar, OfArt())).Owners.Select(owner => owner.Id));
    }

    [Fact]
    public async Task A_goal_the_reader_may_not_read_is_left_out_of_every_list_count_and_choice()
    {
        await Goals(_lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _installs, Visibility = ItemVisibility.Private }, Ct);

        GoalList list = await ReadAsync(_omar, new GoalsQuery { Scope = GoalScope.Team, TeamId = _art, OpenedIds = [_growth, _installs] });

        Assert.Equal([_growth, _android], IdsOf(list.Goals).Order());
        Assert.Equal((1, 1), Assert.Single(list.Goals, row => row.Goal.Id == _growth) is { } growth ? (growth.SubgoalCount, growth.ListedSubgoalCount) : default);
        Assert.Equal([_airFirst], IdsOf(list.SubgoalsOf(_growth)));
        Assert.Empty(list.SubgoalsOf(_installs));
        Assert.Equal(1, Assert.Single((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Subgoals).Goal is { } seen && seen.Id == _airFirst ? 1 : 0);

        await Goals(_lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _growth, Visibility = ItemVisibility.Private }, Ct);
        await Goals(_lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _android, Visibility = ItemVisibility.Private }, Ct);
        Assert.False((await ReadAsync(_omar, OfArt())).HasGoals);
    }

    [Fact]
    public async Task A_goals_page_counts_the_sub_goals_of_each_of_its_sub_goals()
    {
        GoalConnections connections = await Connections(_omar).GetConnectionsAsync(_growth, Ct);

        Assert.Equal([(_installs, 1), (_airFirst, 0)], connections.Subgoals.Select(row => (row.Goal.Id, row.SubgoalCount)));
    }

    private static IEnumerable<long> IdsOf(IEnumerable<GoalListRow> rows) => rows.Select(row => row.Goal.Id);

    private GoalsQuery OfArt() => new() { Scope = GoalScope.Team, TeamId = _art };

    private Task<GoalList> ReadAsync(TestWorkspace.Member member, GoalsQuery query) => Goals(member).GetGoalsAsync(query, Ct);

    /// <summary>The ids of the goals at the top of Art's list, closed ones shown, that <paramref name="statuses" /> leaves.</summary>
    private async Task<IEnumerable<long>> WithStatusAsync(params GoalStatusFilter[] statuses)
    {
        GoalsQuery query = OfArt();
        (query.Statuses, query.IsClosedShown) = (statuses, true);
        return IdsOf((await ReadAsync(_omar, query)).Goals);
    }

    private Task<long> MakeAsync(TestWorkspace.Member member, NewGoalForm form) => Goals(member).CreateGoalAsync(form, Ct);

    private Task NestAsync((long GoalId, long SubgoalId) nesting) =>
        Connections(_lina).ConnectAsync(new GoalItemForm { GoalId = nesting.GoalId, Kind = GoalItemKind.Goal, ItemId = nesting.SubgoalId }, Ct);

    private Task CloseAsync(long goalId) => Updates().CloseAsync(new GoalClosingForm { GoalId = goalId, Result = GoalStatus.Achieved }, Ct);

    private Task PostAsync((long GoalId, GoalStatus Status) update) => Updates().PostAsync(new NewGoalStatusUpdateForm { GoalId = update.GoalId, Value = update.Status, Title = "Now" }, Ct);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private IGoalConnectionService Connections(TestWorkspace.Member member) => _workspace.Server.Api<IGoalConnectionService>(member.Browser);

    private IGoalProgressService Progress(TestWorkspace.Member member) => _workspace.Server.Api<IGoalProgressService>(member.Browser);

    private IGoalStatusUpdateService Updates() => _workspace.Server.Api<IGoalStatusUpdateService>(_lina.Browser);
}
