using System.Net;
using Hasana.Application.Goals;
using Hasana.Application.Import;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the goals of the crawl arrive connected to, how far that makes them and what the Import report says of the rest.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaConnectedGoalImportTests(PostgresContainer postgres) : AsanaGoalImportTestsBase(postgres)
{
    private const string BY_SUBGOALS = """{"unit":"percentage","progress_source":"subgoal_progress","current_number_value":0.62,"current_display_value":"62%"}""";

    private const string BY_MILESTONES = """{"unit":"percentage","progress_source":"project_milestone_completion","current_number_value":0.5,"current_display_value":"50%"}""";

    [Fact]
    public async Task Sub_goals_projects_and_portfolios_that_arrived_are_connected_with_their_weights_in_proportion()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        Crawl.OfferGoals(("6001", "Grow", null, []), ("6002", "Win", null, []), ("6003", "Keep", null, []), ("6004", "Idle", null, []));
        Measure("6001", BY_SUBGOALS);
        MeasureByHand("6002", 0.2m);
        MeasureByHand("6003", 0.8m);
        MeasureByHand("6004", 1);
        Connect("6001", ("6002", "goal", "0.5"), ("6003", "goal", "1.5"), ("6004", "goal", "0"), ("1001", "project", "0"), ("4001", "portfolio", "0"));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        GoalConnections connections = await ConnectionsAsync("Grow");
        Assert.Equal([("Win", 1, GoalItemCounting.Counted), ("Keep", 3, GoalItemCounting.Counted), ("Idle", 0, GoalItemCounting.Related)], connections.Subgoals.Select(row => (row.Goal.Name, row.Weight, row.Counting)));
        Assert.Equal([("Spring release", 1, GoalItemCounting.Related), ("Launches", 1, GoalItemCounting.Related)], connections.Work.Select(row => (row.Name, row.Weight, row.Counting)));
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), 65m), await ProgressAsync("Grow"));
        Assert.Equal([], await GoalEntriesAsync());
    }

    [Fact]
    public async Task What_would_close_a_circle_was_not_imported_or_is_a_task_is_left_out_and_listed()
    {
        Crawl.OfferGoals(("6001", "Grow", null, ["6002", "6001"]), ("6002", "Win", null, ["6003"]), ("6003", "Keep", null, ["6001", "1003", "1002", "2001", "6999"]));
        await Crawl.CrawlAsync();

        await LoadTrialAsync(await TrialAsync("Lobby"));

        List<(string Goal, string Item)> connected = [];
        foreach (string goal in new[] { "Grow", "Win", "Keep" })
        {
            GoalConnections connections = await ConnectionsAsync(goal);
            connected.AddRange(connections.Subgoals.Select(row => (goal, row.Goal.Name)).Concat(connections.Work.Select(row => (goal, row.Name))));
        }

        Assert.Equal([("Grow", "Win"), ("Win", "Keep"), ("Keep", "Lobby")], connected);
        Assert.Equal(
            [
                ("Grow", ImportReportKind.GoalCircleDropped, "Item 6001"), ("Keep", ImportReportKind.GoalItemDropped, "Item 1002"), ("Keep", ImportReportKind.GoalItemDropped, "Item 6999"),
                ("Keep", ImportReportKind.GoalCircleDropped, "Item 6001"), ("Keep", ImportReportKind.GoalTaskDropped, "Item 2001"),
            ],
            await GoalEntriesAsync());
    }

    [Fact]
    public async Task An_automatic_goal_counts_what_arrived_and_the_report_gives_its_figures_in_Asana_and_in_Hasana()
    {
        Crawl.Fill("1001",
            """[{"gid":"2001","name":"Alpha","resource_subtype":"milestone","completed":true,"num_subtasks":0},{"gid":"2002","name":"Beta","resource_subtype":"milestone","completed":false,"num_subtasks":0},{"gid":"2003","name":"Final","resource_subtype":"milestone","completed":false,"num_subtasks":0}]""");
        Crawl.OfferGoals(("6001", "Average", null, ["6005", "6999"]), ("6002", "Milestones", null, ["1001", "1002"]), ("6003", "Unhurt", null, ["6005", "2001"]), ("6004", "Emptied", null, ["6999"]), ("6005", "Part", null, []));
        Measure("6001", BY_SUBGOALS);
        Measure("6002", BY_MILESTONES);
        Measure("6003", BY_SUBGOALS);
        Measure("6004", BY_SUBGOALS);
        MeasureByHand("6005", 0.4m);
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync("Old site", ProjectKind.Backlog);

        await Crawl.LoadEverythingAsync();

        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.Milestones), 33m), (await ProgressAsync("Milestones")) is var (measure, current) ? (measure, decimal.Floor(current!.Value)) : default);
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), null), await ProgressAsync("Emptied"));
        IReadOnlyList<ImportReportRow> entries = (await Crawl.ReportAsync()).Entries;
        Assert.Equal([("Average", "62%", 40m), ("Emptied", "62%", null), ("Milestones", "50%", 33m)], entries.Where(entry => entry.Kind == ImportReportKind.GoalFigureChanged).Select(entry => (entry.SourceName, entry.Subject, entry.Figure is { } figure ? (decimal?)decimal.Floor(figure.Number) : null)));
        Assert.Equal([("Milestones", "Item 1002")], entries.Where(entry => entry.Kind == ImportReportKind.GoalBacklogNotCounted).Select(entry => (entry.SourceName, entry.Subject)));
        Assert.Equal(["Unhurt"], entries.Where(entry => entry.Kind == ImportReportKind.GoalTaskDropped).Select(entry => entry.SourceName));
    }

    [Fact]
    public async Task A_goal_whose_connections_Asana_refused_arrives_with_none_and_says_so()
    {
        Crawl.OfferGoals(("6001", "Grow", null, ["6002"]), ("6002", "Win", null, []));
        Measure("6001", BY_SUBGOALS);
        Crawl.Asana.Errors["goal_relationships/6001"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Empty((await ConnectionsAsync("Grow")).Subgoals);
        Assert.Equal([("Grow", ImportReportKind.GoalItemsUnavailable, null), ("Grow", ImportReportKind.GoalFigureChanged, "62%")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_goal_whose_sub_goals_lost_their_measure_or_some_of_what_they_count_says_so_with_its_figures()
    {
        Crawl.OfferGoals(("6001", "Top", null, []), ("6002", "Middle", null, []), ("6003", "Bare", null, []), ("6004", "Steady", null, []), ("6005", "Unmeasured", null, []), ("6006", "Fine", null, ["6004", "6005"]));
        Measure("6001", """{"unit":"percentage","progress_source":"subgoal_progress","current_number_value":0.62}""");
        Measure("6002", BY_SUBGOALS);
        Measure("6003", """{"unit":"none","progress_source":"manual","current_number_value":3}""");
        MeasureByHand("6004", 0.4m);
        Measure("6006", BY_SUBGOALS);
        Connect("6001", ("6002", "goal", "1"), ("6003", "goal", "1"), ("6004", "goal", "1"));
        Connect("6002", ("6004", "goal", "1"), ("6999", "goal", "1"));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        IReadOnlyList<ImportReportRow> entries = (await Crawl.ReportAsync()).Entries;
        Assert.Equal([(ImportReportKind.GoalFigureChanged, null), (ImportReportKind.GoalSubgoalUnmeasured, "Item 6003"), (ImportReportKind.GoalSubgoalChanged, "Item 6002")],
            entries.Where(entry => entry.SourceName == "Top").Select(entry => (entry.Kind, entry.Subject)));
        ImportReportRow figures = Assert.Single(entries, entry => entry is { SourceName: "Top", Kind: ImportReportKind.GoalFigureChanged });
        Assert.Equal((new GoalAmount(GoalMeasureKind.SubgoalAverage, string.Empty, 62), new GoalAmount(GoalMeasureKind.SubgoalAverage, string.Empty, 40)), (figures.AsanaFigure, figures.Figure));
        Assert.DoesNotContain(entries, entry => entry.SourceName == "Fine");
    }

    [Fact]
    public async Task A_sub_goal_that_lost_an_item_but_kept_its_figure_changes_nothing_above_it()
    {
        Crawl.OfferGoals(("6001", "Top", null, ["6002"]), ("6002", "Middle", null, ["6003", "6999"]), ("6003", "Steady", null, []));
        Measure("6001", BY_SUBGOALS);
        Measure("6002", BY_SUBGOALS);
        MeasureByHand("6003", 0.625m);
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([("Middle", ImportReportKind.GoalItemDropped, "Item 6999"), ("Middle", ImportReportKind.GoalFigureChanged, "62%")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task An_item_Asana_withholds_is_reported_with_the_figures_only_when_it_had_a_weight()
    {
        Crawl.OfferGoals(("6001", "Grow", null, []), ("6002", "Win", null, []));
        Measure("6001", BY_SUBGOALS);
        Measure("6002", BY_SUBGOALS);
        Crawl.Asana.Changed["goal_relationships/6001"] = """{"data":[{"gid":"1","contribution_weight":0.5,"supporting_resource":null}]}""";
        Crawl.Asana.Changed["goal_relationships/6002"] = """{"data":[{"gid":"2","contribution_weight":0}]}""";
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([("Grow", ImportReportKind.GoalFigureChanged, "62%"), ("Grow", ImportReportKind.GoalItemWithheld, null), ("Win", ImportReportKind.GoalItemWithheld, null)], await GoalEntriesAsync());
    }

    [Fact]
    public async Task Only_a_Delivery_project_of_weight_0_is_kept_out_by_its_weight_and_counts_once_it_has_one()
    {
        Crawl.Fill("1001", """[{"gid":"2001","name":"Alpha","resource_subtype":"milestone","completed":true,"num_subtasks":0}]""");
        Crawl.OfferGoals(("6001", "Grow", null, []));
        Measure("6001", BY_MILESTONES);
        Connect("6001", ("1001", "project", "0"), ("1002", "project", "0"));
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync("Old site", ProjectKind.Backlog);
        await Crawl.LoadEverythingAsync();

        IReadOnlyList<ConnectedWorkRow> work = (await ConnectionsAsync("Grow")).Work;
        Assert.Equal([("Spring release", 0, true), ("Old site", 0, false)], work.Select(row => (row.Name, row.Weight, row.IsKeptOutByWeight)));
        await Workspace.Server.Api<IGoalConnectionService>(Workspace.Admin.Browser)
            .SetWeightAsync(new GoalItemWeightForm { GoalId = await GoalIdAsync("Grow"), Kind = GoalItemKind.Project, ItemId = work[0].Item.Id, Weight = 1 }, Ct);

        Assert.Equal([(GoalItemCounting.Counted, false), (GoalItemCounting.Related, false)], (await ConnectionsAsync("Grow")).Work.Select(row => (row.Counting, row.IsKeptOutByWeight)));
        Assert.Equal(100, (await ProgressAsync("Grow")).Current);
    }

    [Fact]
    public async Task A_weight_of_0_counts_once_someone_sets_another()
    {
        Crawl.OfferGoals(("6001", "Grow", null, []), ("6002", "Win", null, []));
        Measure("6001", BY_SUBGOALS);
        MeasureByHand("6002", 0.2m);
        Connect("6001", ("6002", "goal", "0"));
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        Assert.Null((await ProgressAsync("Grow")).Current);

        await Workspace.Server.Api<IGoalConnectionService>(Workspace.Admin.Browser)
            .SetWeightAsync(new GoalItemWeightForm { GoalId = await GoalIdAsync("Grow"), Kind = GoalItemKind.Goal, ItemId = await GoalIdAsync("Win"), Weight = 5 }, Ct);

        Assert.Equal(20, (await ProgressAsync("Grow")).Current);
    }

    [Fact]
    public async Task The_progress_line_starts_at_the_import_and_the_report_says_once_that_comments_and_history_stayed_in_Asana()
    {
        Crawl.OfferGoals(("6001", "Grow", null, ["6002"]), ("6002", "Win", null, []));
        MeasureByHand("6002", 0.2m);
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        GoalProgress progress = await Workspace.Server.Api<IGoalProgressService>(Workspace.Admin.Browser).GetProgressAsync(await GoalIdAsync("Win"), Ct);
        GoalValueRow brought = Assert.Single(progress.Values);
        Assert.Equal((20m, progress.LineStartedAt), (brought.Amount.Number, brought.At));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(progress.LineStartedAt, (await db.Goals.SingleAsync(goal => goal.Name == "Win", Ct)).CreatedAt);
        ImportReportRow left = Assert.Single((await Crawl.ReportAsync()).Entries, entry => entry.Kind == ImportReportKind.GoalCommentsLeftOut);
        Assert.True(left.IsAboutWholeLoad);
    }

    [Fact]
    public async Task A_goal_loaded_again_after_its_load_broke_off_is_connected_once_and_removing_the_trial_takes_it_all_away()
    {
        Crawl.OfferGoals(("6001", "Grow", null, ["6002", "6999"]), ("6002", "Win", null, ["1001"]));
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));

        await Crawl.RunAsync(await BreakOffAsync("Grow"));
        await Crawl.UntilLoadedAsync();

        Assert.Equal(["Win"], (await ConnectionsAsync("Grow")).Subgoals.Select(row => row.Goal.Name));
        Assert.Equal([("Grow", ImportReportKind.GoalItemDropped, "Item 6999")], await GoalEntriesAsync());

        await Crawl.Load.RemoveTrialAsync(Ct);

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await db.Goals.CountAsync(Ct), await db.GoalConnections.CountAsync(Ct), await db.ImportReportEntries.CountAsync(Ct)));
    }

    private void MeasureByHand(string gid, decimal share) => Measure(gid, FormattableString.Invariant($$"""{"unit":"percentage","progress_source":"manual","initial_number_value":0,"target_number_value":1,"current_number_value":{{share}}}"""));

    /// <summary>Has Asana connect the goal to exactly <paramref name="items" />, each of the type and with the weight given.</summary>
    private void Connect(string gid, params (string Gid, string Type, string Weight)[] items) => Crawl.Asana.Changed[$"goal_relationships/{gid}"] =
        $$"""{"data":[{{string.Join(',', items.Select(item => $$"""{"gid":"{{gid}}-{{item.Gid}}","contribution_weight":{{item.Weight}},"supporting_resource":{"gid":"{{item.Gid}}","resource_type":"{{item.Type}}","name":"Item {{item.Gid}}"} }"""))}}]}""";

    private async Task<GoalConnections> ConnectionsAsync(string goal) => await Workspace.Server.Api<IGoalConnectionService>(Workspace.Admin.Browser).GetConnectionsAsync(await GoalIdAsync(goal), Ct);
}
