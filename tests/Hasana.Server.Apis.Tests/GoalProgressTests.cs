using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     How goals of Art, under Studio, and of the Organisation are measured by hand: Sara leads Studio, which has no team above it, Lina leads Art, Mona is a member of Art
///     and Omar a member of Air.
/// </summary>
public sealed class GoalProgressTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _goal;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        long art = await _workspace.CreateTeamAsync("Art", studio);
        long air = await _workspace.CreateTeamAsync("Air");
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (air, TeamRole.Member));
        _goal = await Goals(_lina).CreateGoalAsync(New("Double installs", art), Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_goal_starts_without_a_measure_and_then_stands_at_its_starting_value_until_someone_sets_another()
    {
        GoalProgress unmeasured = await ReadAsync(_omar);
        Assert.Equal((GoalMeasure.NONE, false), (unmeasured.Measure, unmeasured.CanSetValue));
        await AssertRefusedAsync(Refusal.GoalMeasureChanged, () => SetAsync(_mona, 5));

        await MeasureAsync(_mona, Number(" SAR ", (200, 50.5m)));

        GoalProgress progress = await ReadAsync(_omar);
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Number, "SAR", 200, 50.5m), 200), (progress.Measure, progress.Current));
        Assert.Empty(progress.Values);

        await SetAsync(_mona, 180.25m);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await SetAsync(_sara, -10);

        progress = await ReadAsync(_omar);
        Assert.Equal((-10, false), (progress.Current, progress.CanSetValue));
        Assert.Equal([(new GoalAmount(GoalMeasureKind.Number, "SAR", 180.25m), "Mona Al-Saud"), (new GoalAmount(GoalMeasureKind.Number, "SAR", -10), "Sara Nasser")],
            progress.Values.Select(value => (value.Amount, value.Person!.Name)));
        Assert.Equal(TimeSpan.FromDays(1), progress.Values[1].At - progress.Values[0].At);
        Assert.True((await ReadAsync(_mona)).CanSetValue);
    }

    [Fact]
    public async Task Another_unit_or_way_begins_a_new_line_and_keeps_the_earlier_values_with_their_unit()
    {
        await MeasureAsync(_mona, Number("hours", (10, 100)));
        await SetAsync(_mona, 40);
        await MeasureAsync(_mona, Number("hours", (20, 80)));

        GoalProgress moved = await ReadAsync(_mona);
        Assert.Equal((40, 1, 0), (moved.Current, moved.Values.Count, moved.EarlierValues.Count));

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await MeasureAsync(_mona, Number("days", (1, 9)));

        GoalProgress renewed = await ReadAsync(_mona);
        Assert.Equal((1, 0), (renewed.Current, renewed.Values.Count));
        Assert.Equal(TimeSpan.FromHours(1), renewed.LineStartedAt - moved.LineStartedAt);
        Assert.Equal(new GoalAmount(GoalMeasureKind.Number, "hours", 40), Assert.Single(renewed.EarlierValues).Amount);

        await SetAsync(_mona, 3);
        await MeasureAsync(_mona, new GoalMeasureForm { Kind = GoalMeasureKind.None });
        await MeasureAsync(_mona, Number("hours", (0, 7)));

        GoalProgress returned = await ReadAsync(_mona);
        Assert.Equal((0, 0), (returned.Current, returned.Values.Count));
        Assert.Equal([("days", 3m), ("hours", 40m)], returned.EarlierValues.Select(value => (value.Amount.Unit, value.Amount.Number)));
    }

    [Fact]
    public async Task Any_value_can_be_removed_and_the_one_before_the_latest_is_then_current_again()
    {
        await MeasureAsync(_mona, Number("hours", (0, 100)));
        await SetAsync(_mona, 10);
        await SetAsync(_mona, 20);
        await SetAsync(_mona, 900);
        IReadOnlyList<GoalValueRow> values = (await ReadAsync(_mona)).Values;

        await AssertRefusedAsync(Refusal.GoalValueNotAllowed, () => Progress(_omar).RemoveValueAsync(_goal, values[2].Id, Ct));
        await Progress(_lina).RemoveValueAsync(_goal, values[2].Id, Ct);
        await Progress(_lina).RemoveValueAsync(_goal, values[0].Id, Ct);

        GoalProgress progress = await ReadAsync(_mona);
        Assert.Equal((20, values[1].Id), (progress.Current, Assert.Single(progress.Values).Id));
        await AssertRefusedAsync(Refusal.UnknownGoalValue, () => Progress(_lina).RemoveValueAsync(_goal, values[2].Id, Ct));
        long other = await Goals(_sara).CreateGoalAsync(New("Other"), Ct);
        await AssertRefusedAsync(Refusal.UnknownGoalValue, () => Progress(_sara).RemoveValueAsync(other, values[1].Id, Ct));

        await MeasureAsync(_mona, new GoalMeasureForm { Kind = GoalMeasureKind.None });
        await Progress(_mona).RemoveValueAsync(_goal, values[1].Id, Ct);
        progress = await ReadAsync(_mona);
        Assert.Empty(progress.Values.Concat(progress.EarlierValues));
        Assert.All(await Goals(_mona).GetActivityAsync(_goal, Ct), entry => Assert.Contains(entry.Kind, new[] { GoalActivityKind.Made, GoalActivityKind.MeasureChanged }));
    }

    [Fact]
    public async Task An_Organisation_goals_owner_sets_its_value_but_not_how_it_is_measured()
    {
        _goal = await Goals(_sara).CreateGoalAsync(New("Enter Egypt"), Ct);
        await MeasureAsync(_sara, Percentage(0, 100));
        await AssertRefusedAsync(Refusal.GoalValueNotAllowed, () => SetAsync(_mona, 10));

        await Goals(_sara).SetOwnerAsync(new GoalOwnerForm { GoalId = _goal, PersonId = _mona.Id }, Ct);
        await SetAsync(_mona, 10);
        await SetAsync(_workspace.Admin, 20);

        GoalProgress progress = await ReadAsync(_mona);
        Assert.Equal((20, true, 2), (progress.Current, progress.CanSetValue, progress.Values.Count));
        await Progress(_mona).RemoveValueAsync(_goal, progress.Values[1].Id, Ct);
        await AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => MeasureAsync(_mona, Percentage(0, 50)));
        await AssertRefusedAsync(Refusal.GoalValueNotAllowed, () => SetAsync(_omar, 30));
    }

    [Fact]
    public async Task Only_whoever_may_change_a_teams_goal_measures_it_and_sets_its_value()
    {
        await MeasureAsync(_mona, Percentage(0, 100));

        foreach (TestWorkspace.Member other in new[] { _omar, _workspace.Admin })
        {
            await AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => MeasureAsync(other, Percentage(0, 50)));
            await AssertRefusedAsync(Refusal.GoalValueNotAllowed, () => SetAsync(other, 30));
        }

        await AssertRefusedAsync(Refusal.UnknownGoal, () => Progress(_mona).GetProgressAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_measure_or_value_that_makes_no_sense_is_refused()
    {
        (Refusal Refusal, GoalMeasureForm Form)[] measures =
        [
            (Refusal.UnknownGoalMeasure, new GoalMeasureForm { Kind = (GoalMeasureKind)99, Start = 0, Target = 1 }),
            (Refusal.InvalidGoalUnit, Number(" ", (0, 1))),
            (Refusal.InvalidGoalUnit, Number(new string('u', GoalMeasure.MAX_UNIT_LENGTH + 1), (0, 1))),
            (Refusal.InvalidGoalNumber, new GoalMeasureForm { Kind = GoalMeasureKind.Percentage, Target = 1 }),
            (Refusal.InvalidGoalNumber, new GoalMeasureForm { Kind = GoalMeasureKind.Percentage, Start = 1 }),
            (Refusal.InvalidGoalNumber, Percentage(0, GoalMeasure.MAX_NUMBER + 1)),
            (Refusal.InvalidGoalNumber, Percentage(0.00001m, 1)),
            (Refusal.GoalTargetIsStart, Percentage(5, 5)),
        ];
        foreach ((Refusal refusal, GoalMeasureForm form) in measures)
            await AssertRefusedAsync(refusal, () => MeasureAsync(_mona, form));

        await MeasureAsync(_mona, Percentage(-GoalMeasure.MAX_NUMBER, GoalMeasure.MAX_NUMBER));
        await AssertRefusedAsync(Refusal.InvalidGoalNumber, () => SetAsync(_mona, null));
        await AssertRefusedAsync(Refusal.InvalidGoalNumber, () => SetAsync(_mona, -GoalMeasure.MAX_NUMBER - 1));
        await SetAsync(_mona, 0.1234m);
        Assert.Equal(0.1234m, (await ReadAsync(_mona)).Current);
    }

    [Fact]
    public async Task Of_two_measures_sent_at_once_one_is_refused_and_so_is_a_value_meant_for_the_line_that_ended()
    {
        await MeasureAsync(_mona, Number("hours", (0, 100)));
        GoalProgress seen = await ReadAsync(_mona);

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => Progress(_lina).SetMeasureAsync(Named(Number("SAR", (0, 100)), seen), Ct)),
            TestWorkspace.OutcomeAsync(() => Progress(_mona).SetMeasureAsync(Named(Number("days", (0, 100)), seen), Ct)));

        Assert.Equal([null, Refusal.GoalMeasureChanged], outcomes.Order());
        await AssertRefusedAsync(Refusal.GoalMeasureChanged, () => Progress(_mona).SetValueAsync(new GoalValueForm { GoalId = _goal, Line = seen.Line, Number = 40 }, Ct));
        GoalProgress progress = await ReadAsync(_mona);
        Assert.Equal((outcomes[0] is null ? "SAR" : "days", 0), (progress.Measure.Unit, progress.Values.Count));
    }

    [Fact]
    public async Task A_value_sent_at_once_with_another_unit_is_refused_or_kept_as_an_earlier_one()
    {
        await MeasureAsync(_mona, Number("unit", (0, 100)));
        int kept = 0;
        for (int round = 1; round <= RACES; round++)
        {
            int value = round;
            GoalProgress seen = await ReadAsync(_mona);
            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => Progress(_lina).SetMeasureAsync(Named(Number($"unit {value}", (0, 100)), seen), Ct)),
                TestWorkspace.OutcomeAsync(() => Progress(_mona).SetValueAsync(new GoalValueForm { GoalId = _goal, Line = seen.Line, Number = value }, Ct)));

            Assert.Null(outcomes[0]);
            Assert.Contains(outcomes[1], new Refusal?[] { null, Refusal.GoalMeasureChanged });
            GoalProgress progress = await ReadAsync(_mona);
            Assert.Equal((0, 0), (progress.Current, progress.Values.Count));
            if (outcomes[1] is null)
            {
                kept++;
                Assert.Equal(seen.Measure.AmountOf(round), progress.EarlierValues[0].Amount);
            }

            Assert.Equal(kept, progress.EarlierValues.Count);
        }
    }

    [Fact]
    public async Task A_measure_sent_from_one_that_has_changed_since_is_refused_and_undoes_nothing()
    {
        await MeasureAsync(_mona, Percentage(0, 100));
        GoalProgress seen = await ReadAsync(_mona);
        await MeasureAsync(_lina, Percentage(0, 200));

        await AssertRefusedAsync(Refusal.GoalMeasureChanged, () => Progress(_mona).SetMeasureAsync(Named(Percentage(10, 100), seen), Ct));

        GoalProgress current = await ReadAsync(_mona);
        Assert.Equal((seen.Line, 0m, 200m), (current.Line, current.Measure.Start, current.Measure.Target));
        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => Progress(_mona).SetMeasureAsync(Named(Percentage(10, 200), current), Ct)),
            TestWorkspace.OutcomeAsync(() => Progress(_lina).SetMeasureAsync(Named(Percentage(0, 300), current), Ct)));
        Assert.Equal([null, Refusal.GoalMeasureChanged], outcomes.Order());
        GoalMeasure measure = (await ReadAsync(_mona)).Measure;
        Assert.Equal(outcomes[0] is null ? (10m, 200m) : (0m, 300m), (measure.Start, measure.Target));
    }

    [Fact]
    public async Task Activity_keeps_each_change_of_measure_but_no_value_and_reaching_the_target_tells_nobody()
    {
        await MeasureAsync(_mona, Percentage(0, 50));
        await MeasureAsync(_mona, Percentage(0, 50));
        await MeasureAsync(_lina, Percentage(0, 80));
        await SetAsync(_mona, 80);
        await SetAsync(_mona, 120);

        GoalDetail detail = await Goals(_omar).GetGoalAsync(_goal, Ct);
        GoalMeasure first = new(GoalMeasureKind.Percentage, string.Empty, 0, 50);
        Assert.Equal([("Lina Haddad", first, first with { Target = 80 }), ("Mona Al-Saud", GoalMeasure.NONE, first), ("Lina Haddad", null, null)],
            detail.LatestActivity.Select(entry => (entry.Actor.Name, entry.FromMeasure, entry.ToMeasure)));
        foreach (TestWorkspace.Member member in new[] { _sara, _lina, _mona, _omar })
            Assert.Empty(await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task The_goals_page_hears_of_a_value_set_and_one_removed()
    {
        await MeasureAsync(_mona, Percentage(0, 100));
        ChangeSignal page = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, _goal), page.SignalAsync);

        await SetAsync(_mona, 10);
        await page.WaitAsync();
        await Progress(_mona).RemoveValueAsync(_goal, Assert.Single((await ReadAsync(_mona)).Values).Id, Ct);
        await page.WaitAsync();
    }

    [Fact]
    public async Task An_agent_measures_no_goal_and_sets_no_value()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Sara Nasser", (await workspace.CreateTeamAsync("Studio"), TeamRole.Lead));
        long goal = await workspace.Server.Api<IGoalService>(lead.Browser).CreateGoalAsync(New("Enter Egypt"), Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        foreach (string tool in new[] { "test_measure_goal", "test_set_goal_value" })
        {
            CallToolResult refused = await agent.CallToolAsync(tool, new Dictionary<string, object?> { ["goalId"] = goal }, cancellationToken: Ct);
            Assert.Equal("Refused: GoalChangeNotForAgents.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        }
    }

    private static Task AssertRefusedAsync(Refusal refusal, Func<Task> change) => TestWorkspace.AssertRefusedAsync(refusal, change);

    private static NewGoalForm New(string name, long? teamId = null) =>
        new() { Name = name, TeamId = teamId, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) };

    private static GoalMeasureForm Percentage(decimal start, decimal target) => new() { Kind = GoalMeasureKind.Percentage, Start = start, Target = target };

    private static GoalMeasureForm Number(string unit, (decimal Start, decimal Target) between) =>
        new() { Kind = GoalMeasureKind.Number, Unit = unit, Start = between.Start, Target = between.Target };

    private Task<GoalProgress> ReadAsync(TestWorkspace.Member member) => Progress(member).GetProgressAsync(_goal, Ct);

    /// <summary>Measures the goal by <paramref name="form" /> as <paramref name="member" />, who has just read it.</summary>
    private async Task MeasureAsync(TestWorkspace.Member member, GoalMeasureForm form) =>
        await Progress(member).SetMeasureAsync(Named(form, await ReadAsync(member)), Ct);

    /// <summary>Sets the goal's value as <paramref name="member" />, who has just read it.</summary>
    private async Task SetAsync(TestWorkspace.Member member, decimal? number) =>
        await Progress(member).SetValueAsync(new GoalValueForm { GoalId = _goal, Line = (await ReadAsync(member)).Line, Number = number }, Ct);

    /// <summary><paramref name="form" /> for the goal as <paramref name="seen" />.</summary>
    private GoalMeasureForm Named(GoalMeasureForm form, GoalProgress seen)
    {
        (form.GoalId, form.Line, form.Seen) = (_goal, seen.Line, seen.Measure);
        return form;
    }

    private IGoalProgressService Progress(TestWorkspace.Member member) => _workspace.Server.Api<IGoalProgressService>(member.Browser);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);
}
