using Hasana.Application.Agents;
using Hasana.Application.Goals;
using Hasana.Application.Likes;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Goals;
using Hasana.Domain.Likes;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads the goals of <see cref="GoalStatusUpdateTestsBase" /> with, driven through the MCP endpoint by connections that may only read.</summary>
public sealed class AgentGoalToolTests(PostgresContainer postgres) : GoalStatusUpdateTestsBase(postgres)
{
    private const int VALUES_SHOWN = 50;

    [Fact]
    public async Task List_goals_gives_period_owner_status_and_progress_and_sub_goals_once_their_goal_is_opened()
    {
        long subgoal = await MakeAsync("Hire painters");
        await ConnectAsync(Goal, new GoalItem(GoalItemKind.Goal, subgoal));
        await SetValueAsync(50);
        await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.AtRisk)), Ct);
        await using McpClient huda = await OpenAsync(Huda);

        GoalList folded = await ListAsync(huda, new { scope = "Team", teamId = Art });
        GoalList opened = await ListAsync(huda, new { scope = "Team", teamId = Art, openedIds = new[] { Goal } });

        GoalListRow row = Assert.Single(folded.Goals);
        Assert.Equal((Goal, "Mona Al-Saud", GoalPeriodKind.Year, GoalStatus.AtRisk, 50m, 1),
            (row.Goal.Id, row.Goal.Owner!.Name, row.Goal.Period.Kind, row.Goal.Status, row.Standing!.Current, row.SubgoalCount));
        Assert.Empty(folded.SubgoalsOf(Goal));
        Assert.Equal([subgoal], opened.SubgoalsOf(Goal).Select(goal => goal.Goal.Id));
    }

    [Fact]
    public async Task List_goals_shows_the_Organisations_goals_or_the_persons_own_open_ones_unless_closed_ones_are_asked_for()
    {
        await using McpClient omar = await OpenAsync(Omar);

        Assert.Contains(OrganisationGoal, IdsOf(await ListAsync(omar, new { })));
        Assert.DoesNotContain(Goal, IdsOf(await ListAsync(omar, new { })));
        Assert.Equal([OrganisationGoal], IdsOf(await ListAsync(omar, new { scope = "Mine" })));
        await CloseAsync(Workspace.Admin, (OrganisationGoal, GoalStatus.Missed));

        Assert.Empty(IdsOf(await ListAsync(omar, new { scope = "Mine" })));
        Assert.Equal([OrganisationGoal], IdsOf(await ListAsync(omar, new { scope = "Mine", isClosedShown = true })));
        await omar.AssertRefusedAsync(Refusal.UnknownTeam, ("list_goals", McpClientCalls.Args(new { query = new { scope = "Team", teamId = TestWorkspace.UNKNOWN_ID } })));
    }

    [Fact]
    public async Task Get_goal_gives_its_description_progress_and_Status_updates_with_their_Likes()
    {
        await Goals(Lina).DescribeAsync(new GoalDescriptionForm { GoalId = Goal, Description = $"Bring **everyone**, ask [x](hasana:person/{Omar.Id})" }, Ct);
        await SetValueAsync(20);
        NewGoalStatusUpdateForm first = Reporting((Goal, GoalStatus.OnTrack));
        first.CurrentProgress = "Went *well*";
        long earlier = await Updates(Mona).PostAsync(first, Ct);
        await SetValueAsync(50);
        long latest = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.AtRisk), "Week two"), Ct);
        await Workspace.Server.Api<ILikeService>(Omar.Browser).SetLikeAsync(new LikeForm { Kind = LikedKind.GoalStatusUpdate, ItemId = latest, IsLiked = true }, Ct);
        await using McpClient huda = await OpenAsync(Huda);

        AgentGoalDetail goal = await GetAsync(huda, new { goalId = Goal, statusUpdateId = earlier });

        Assert.Equal(("Grow signups", "Art", new AgentNamed(Mona.Id, "Mona Al-Saud"), GoalStatus.AtRisk), (goal.Goal.Name, goal.Goal.TeamName, goal.Owner, goal.Goal.Status));
        Assert.Equal($"Bring **everyone**, ask [@Omar Nasser](hasana:person/{Omar.Id})", goal.Description);
        Assert.Equal((50m, 2), (goal.Progress.Current, goal.Progress.ValueCount));
        Assert.Equal([50m, 20m], goal.Progress.LatestValues.Select(value => value.Amount.Number));
        Assert.Equal(("Week two", 50m, 1), (goal.LatestStatusUpdate!.Summary.Title, goal.LatestStatusUpdate.Progress!.Current, goal.LatestStatusUpdate.Likes!.Count));
        Assert.Equal([earlier], goal.EarlierStatusUpdates.Select(update => update.Id));
        Assert.Equal(("Went *well*", 20m), (goal.RequestedStatusUpdate!.CurrentProgress, goal.RequestedStatusUpdate.Progress!.Current));
    }

    [Fact]
    public async Task Get_goal_shows_the_newest_values_those_from_before_another_measure_last_and_says_how_many_there_are()
    {
        for (int value = 1; value <= VALUES_SHOWN; value++)
            await SetValueAsync(value);

        GoalProgress before = await Progress(Lina).GetProgressAsync(Goal, Ct);
        await Progress(Lina).SetMeasureAsync(new GoalMeasureForm { GoalId = Goal, Line = before.Line, Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100, Seen = before.Measure }, Ct);
        await SetValueAsync(5);
        await using McpClient huda = await OpenAsync(Huda);

        AgentGoalProgress progress = (await GetAsync(huda, new { goalId = Goal })).Progress;

        Assert.Equal((VALUES_SHOWN + 1, VALUES_SHOWN), (progress.ValueCount, progress.LatestValues.Count));
        Assert.Equal([new GoalAmount(GoalMeasureKind.Percentage, string.Empty, 5), new GoalAmount(GoalMeasureKind.Number, "hours", 50)], progress.LatestValues.Take(2).Select(value => value.Amount));
    }

    [Fact]
    public async Task Get_goal_names_what_it_is_connected_to_and_only_counts_by_kind_what_the_person_may_not_read()
    {
        long release = await Lina.CreateProjectAsync("Release", Art);
        long secret = await Lina.CreateProjectAsync("Secret launch", (Art, ItemVisibility.Private));
        long board = await Workspace.Server.Api<IPortfolioService>(Lina.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Secret board", TeamId = Art, Visibility = ItemVisibility.Private }, Ct);
        long subgoal = await MakeAsync("Hire painters");
        long hidden = await MakeAsync("Secret aim", ItemVisibility.Private);
        foreach (GoalItem item in new GoalItem[] { new(GoalItemKind.Project, release), new(GoalItemKind.Project, secret), new(GoalItemKind.Portfolio, board), new(GoalItemKind.Goal, subgoal), new(GoalItemKind.Goal, hidden) })
            await ConnectAsync(Goal, item);

        await using McpClient huda = await OpenAsync(Huda);
        await using McpClient mona = await OpenAsync(Mona);

        AgentGoalDetail seen = await GetAsync(huda, new { goalId = Goal });
        string text = McpClientCalls.TextOf(await huda.CallToolAsync("get_goal", McpClientCalls.Args(new { goalId = Goal }), cancellationToken: Ct));
        AgentGoalDetail whole = await GetAsync(mona, new { goalId = Goal });

        Assert.Equal(["Hire painters"], seen.Subgoals.Select(row => row.Goal.Name));
        Assert.Equal(["Release"], seen.Work.Select(row => row.Name));
        Assert.Equal([new AgentHiddenItems(AccessItemKind.Project, 1), new AgentHiddenItems(AccessItemKind.Portfolio, 1), new AgentHiddenItems(AccessItemKind.Goal, 1)], seen.HiddenItems);
        Assert.DoesNotContain("Secret", text, StringComparison.Ordinal);
        Assert.Equal((2, 3, 0), (whole.Subgoals.Count, whole.Work.Count, whole.HiddenItems.Count));
        Assert.Equal(["Grow signups"], (await GetAsync(huda, new { goalId = subgoal })).Parents.Select(goal => goal.Name));
        await huda.AssertRefusedAsync(Refusal.UnknownGoal, ("get_goal", McpClientCalls.Args(new { goalId = hidden })));
        long other = await Updates(Workspace.Admin).PostAsync(Reporting((OrganisationGoal, GoalStatus.OnTrack)), Ct);
        await huda.AssertRefusedAsync(Refusal.UnknownStatusUpdate, ("get_goal", McpClientCalls.Args(new { goalId = Goal, statusUpdateId = other })));
    }

    [Fact]
    public async Task Get_project_and_get_portfolio_give_the_connected_goals_the_person_may_read()
    {
        long release = await Lina.CreateProjectAsync("Release", Art);
        IPortfolioService portfolios = Workspace.Server.Api<IPortfolioService>(Lina.Browser);
        long launches = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = Art }, Ct);
        long hidden = await MakeAsync("Secret aim", ItemVisibility.Private);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = launches, AddedProjectIds = [release] }, Ct);
        await SetValueAsync(50);
        foreach (long goal in new[] { Goal, hidden })
        {
            await ConnectAsync(goal, new GoalItem(GoalItemKind.Project, release));
            await ConnectAsync(goal, new GoalItem(GoalItemKind.Portfolio, launches));
        }

        await using McpClient huda = await OpenAsync(Huda);
        await using McpClient mona = await OpenAsync(Mona);

        AgentProject project = await huda.ReadAsync<AgentProject>("get_project", new { projectId = release });
        PortfolioDetail portfolio = await huda.ReadAsync<PortfolioDetail>("get_portfolio", new { portfolioId = launches });

        GoalRow onProject = Assert.Single(project.Goals);
        Assert.Equal((Goal, 50m), (onProject.Goal.Id, onProject.Standing!.Current));
        Assert.Equal([Goal], portfolio.Goals.Select(row => row.Goal.Id));
        Assert.Equal([Goal], Assert.Single(portfolio.Projects).Goals.Select(goal => goal.Id));
        Assert.Equal(2, (await mona.ReadAsync<AgentProject>("get_project", new { projectId = release })).Goals.Count);
    }

    [Fact]
    public async Task No_tool_changes_a_goal_its_value_or_its_updates()
    {
        await using McpClient lina = await OpenAsync(Lina, AgentAccess.ReadAndChange);

        IEnumerable<McpClientTool> tools = (await lina.ListToolsAsync(cancellationToken: Ct)).Where(tool => tool.Name.Contains("goal", StringComparison.Ordinal));

        Assert.Equal([("get_goal", true), ("list_goals", true)], tools.OrderBy(tool => tool.Name, StringComparer.Ordinal).Select(tool => (tool.Name, tool.ProtocolTool.Annotations!.ReadOnlyHint)));
    }

    private static IEnumerable<long> IdsOf(GoalList list) => list.Goals.Select(row => row.Goal.Id);

    private static Task<GoalList> ListAsync(McpClient agent, object query) => agent.ReadAsync<GoalList>("list_goals", new { query });

    private static Task<AgentGoalDetail> GetAsync(McpClient agent, object arguments) => agent.ReadAsync<AgentGoalDetail>("get_goal", arguments);

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadOnly) =>
        await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    /// <summary>Has Lina make a goal of Art for the first quarter of 2027.</summary>
    private Task<long> MakeAsync(string name, ItemVisibility visibility = ItemVisibility.Public) =>
        Goals(Lina).CreateGoalAsync(new NewGoalForm { Name = name, TeamId = Art, Visibility = visibility, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) }, Ct);

    private Task ConnectAsync(long goalId, GoalItem item) =>
        Workspace.Server.Api<IGoalConnectionService>(Lina.Browser).ConnectAsync(new GoalItemForm { GoalId = goalId, Kind = item.Kind, ItemId = item.Id }, Ct);
}
