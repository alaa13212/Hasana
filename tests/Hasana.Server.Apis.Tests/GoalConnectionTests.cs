using Hasana.Application.AccessRequests;
using Hasana.Application.Deletion;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     What Art's goals are connected to: Lina leads Art and Mona is a member of it, Huda leads Air and Omar belongs to no team. Release is a Public project of Art, Zeppelin a
///     Private one, and Launches a Public portfolio.
/// </summary>
public sealed class GoalConnectionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _air;
    private long _release;
    private long _zeppelin;
    private long _launches;
    private long _growth;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        _air = await _workspace.CreateTeamAsync("Air", studio);
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_air, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _release = await _mona.CreateProjectAsync("Spring release", _art);
        _zeppelin = await _mona.CreateProjectAsync("Zeppelin", (_art, ItemVisibility.Private));
        _launches = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
        _growth = await MakeGoalAsync("Growth");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_may_change_the_goal_connects_goals_projects_and_portfolios_with_a_weight_of_one_and_others_are_refused()
    {
        long installs = await MakeGoalAsync("Installs");
        long ofAir = await Goals(_huda).CreateGoalAsync(New("Air first", _air), Ct);

        foreach (GoalItem item in new[] { SubGoal(installs), SubGoal(ofAir), Project(_release), Portfolio(_launches) })
            await ConnectAsync(_mona, In(_growth, item));

        GoalConnections seen = await Connections(_omar).GetConnectionsAsync(_growth, Ct);
        Assert.Equal([("Installs", 1), ("Air first", 1)], seen.Subgoals.Select(row => (row.Goal.Name, row.Weight)));
        Assert.Equal([(Project(_release), "Spring release", "Art", 1), (Portfolio(_launches), "Launches", "Art", 1)], seen.Work.Select(row => (row.Item, row.Name, row.TeamName, row.Weight)));
        Assert.False(seen.HasHiddenItems);
        foreach (TestWorkspace.Member other in new[] { _huda, _omar, _workspace.Admin })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => ConnectAsync(other, In(_growth, SubGoal(ofAir))));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => DisconnectAsync(other, In(_growth, Project(_release))));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => WeighAsync(other, (Project(_release), 2)));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Connections(other).GetChoicesAsync(_growth, GoalChoiceKind.Goal, Ct));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoalItemKind, () => ConnectAsync(_mona, In(_growth, new GoalItem((GoalItemKind)9, _release))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => ConnectAsync(_mona, In(_growth, SubGoal(TestWorkspace.UNKNOWN_ID))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => ConnectAsync(_mona, In(TestWorkspace.UNKNOWN_ID, Project(_release))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Connections(_mona).GetConnectionsAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task Only_someone_who_can_read_a_connected_item_connects_disconnects_or_reweights_it_and_connecting_grants_nothing()
    {
        long secret = await _huda.CreateProjectAsync("Air only", (_air, ItemVisibility.Private));
        long board = await Portfolios(_huda).CreatePortfolioAsync(new NewPortfolioForm { Name = "Air board", TeamId = _air, Visibility = ItemVisibility.Private }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => ConnectAsync(_mona, In(_growth, Project(secret))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => ConnectAsync(_mona, In(_growth, Portfolio(board))));
        await Projects(_huda).AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _lina.Id }, Ct);
        await ConnectAsync(_lina, In(_growth, Project(secret)));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => WeighAsync(_mona, (Project(secret), 5)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => DisconnectAsync(_mona, In(_growth, Project(secret))));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Projects(_mona).GetProjectSettingsAsync(secret, Ct));
        Assert.Equal((0, true), await SeenWorkAsync(_mona));
        Assert.Equal((1, false), await SeenWorkAsync(_lina));
    }

    [Fact]
    public async Task A_goal_sits_under_several_at_any_depth_and_one_that_closes_a_circle_is_refused()
    {
        long other = await MakeGoalAsync("Another");
        long middle = await MakeGoalAsync("Middle");
        long deep = await MakeGoalAsync("Deep");
        await ConnectAsync(_mona, In(_growth, SubGoal(middle)));
        await ConnectAsync(_mona, In(other, SubGoal(middle)));
        await ConnectAsync(_mona, In(middle, SubGoal(deep)));

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalCycle, () => ConnectAsync(_mona, In(_growth, SubGoal(_growth))));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalCycle, () => ConnectAsync(_mona, In(deep, SubGoal(_growth))));
        await ConnectAsync(_mona, In(_growth, SubGoal(deep)));

        Assert.Equal(["Another", "Growth"], (await Connections(_omar).GetConnectionsAsync(middle, Ct)).Parents.Select(goal => goal.Name));
        Assert.Equal(["Growth", "Middle"], (await Connections(_omar).GetConnectionsAsync(deep, Ct)).Parents.Select(goal => goal.Name));
        Assert.Empty((await Connections(_omar).GetConnectionsAsync(deep, Ct)).Subgoals);
    }

    [Fact]
    public async Task Two_people_putting_two_goals_under_each_other_at_once_leave_one_nesting()
    {
        long installs = await MakeGoalAsync("Installs");

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => ConnectAsync(_mona, In(_growth, SubGoal(installs)))),
            TestWorkspace.OutcomeAsync(() => ConnectAsync(_lina, In(installs, SubGoal(_growth)))));

        Assert.Equal([null, Refusal.GoalCycle], outcomes.Order());
        Assert.Equal(1, (await Connections(_mona).GetConnectionsAsync(_growth, Ct)).Subgoals.Count + (await Connections(_mona).GetConnectionsAsync(installs, Ct)).Subgoals.Count);
    }

    [Fact]
    public async Task Two_people_connecting_the_same_item_at_once_list_and_record_it_once()
    {
        await Task.WhenAll(ConnectAsync(_mona, In(_growth, Project(_release))), ConnectAsync(_lina, In(_growth, Project(_release))));

        Assert.Equal((1, false), await SeenWorkAsync(_omar));
        Assert.Single(await Goals(_omar).GetActivityAsync(_growth, Ct), entry => entry.Kind == GoalActivityKind.ItemConnected);
    }

    [Fact]
    public async Task What_may_be_connected_leaves_out_what_is_connected_unreadable_archived_or_above_the_goal()
    {
        long parent = await MakeGoalAsync("Parent");
        long sibling = await MakeGoalAsync("Sibling");
        await ConnectAsync(_mona, In(parent, SubGoal(_growth)));
        long secret = await _huda.CreateProjectAsync("Air only", (_air, ItemVisibility.Private));
        long old = await _mona.CreateProjectAsync("Old", _art);
        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = old, IsArchived = true }, Ct);
        await ConnectAsync(_mona, In(_growth, Project(_release)));
        long backlog = await Projects(_mona).CreateProjectAsync(new NewProjectForm { Name = "Requests", TeamId = _art, Kind = ProjectKind.Backlog }, Ct);

        List<long> goals = (await Connections(_mona).GetChoicesAsync(_growth, GoalChoiceKind.Goal, Ct)).Select(choice => choice.Id).ToList();
        IReadOnlyList<GoalItemChoice> projects = await Connections(_mona).GetChoicesAsync(_growth, GoalChoiceKind.Project, Ct);

        Assert.Contains(sibling, goals);
        Assert.Empty(goals.Intersect([parent, _growth]));
        Assert.Contains(new GoalItemChoice(_zeppelin, "Zeppelin", "Art") { IsDelivery = true }, projects);
        Assert.Empty(projects.Select(choice => choice.Id).Intersect([_release, secret, old]));
        IReadOnlyList<GoalItemChoice> delivery = await Connections(_mona).GetChoicesAsync(_growth, GoalChoiceKind.DeliveryProject, Ct);
        IReadOnlyList<GoalItemChoice> backlogs = await Connections(_mona).GetChoicesAsync(_growth, GoalChoiceKind.Backlog, Ct);
        Assert.Contains(new GoalItemChoice(backlog, "Requests", "Art"), backlogs);
        Assert.Equal([_zeppelin, backlog], projects.Select(choice => choice.Id).Intersect([_zeppelin, backlog]).Order());
        Assert.Contains(_zeppelin, delivery.Select(choice => choice.Id));
        Assert.DoesNotContain(backlog, delivery.Select(choice => choice.Id));
        Assert.DoesNotContain(_zeppelin, backlogs.Select(choice => choice.Id));
        Assert.Contains(new GoalItemChoice(_launches, "Launches", "Art"), await Connections(_mona).GetChoicesAsync(_growth, GoalChoiceKind.Portfolio, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoalItemKind, () => Connections(_mona).GetChoicesAsync(_growth, (GoalChoiceKind)9, Ct));
    }

    [Fact]
    public async Task A_weight_is_a_whole_number_from_1_to_100_of_a_connected_item()
    {
        await ConnectAsync(_mona, In(_growth, Project(_release)));

        await WeighAsync(_mona, (Project(_release), 100));

        Assert.Equal(100, Assert.Single((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Work).Weight);
        foreach (int weight in new[] { 0, -1, 101 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalWeight, () => WeighAsync(_mona, (Project(_release), weight)));

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalItemNotConnected, () => WeighAsync(_mona, (Portfolio(_launches), 2)));
        await ConnectAsync(_mona, In(_growth, Project(_release)));
        Assert.Equal(100, Assert.Single((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Work).Weight);
    }

    [Fact]
    public async Task Goal_activity_records_connections_on_the_goal_alone_a_private_item_without_its_name_and_tells_nobody()
    {
        long installs = await Goals(_lina).CreateGoalAsync(New("Installs", _art), Ct);
        await ConnectAsync(_mona, In(_growth, SubGoal(installs)));
        await ConnectAsync(_mona, In(_growth, Project(_zeppelin)));
        await WeighAsync(_mona, (Project(_zeppelin), 3));
        await WeighAsync(_mona, (Project(_zeppelin), 3));
        await DisconnectAsync(_mona, In(_growth, Project(_zeppelin)));
        await DisconnectAsync(_mona, In(_growth, Project(_zeppelin)));
        await ConnectAsync(_mona, In(_growth, Portfolio(_launches)));

        Assert.Equal(
        [
            (GoalActivityKind.ItemConnected, GoalItemKind.Portfolio, "Launches", null, null),
            (GoalActivityKind.ItemDisconnected, GoalItemKind.Project, "Zeppelin", null, null),
            (GoalActivityKind.ItemReweighted, GoalItemKind.Project, "Zeppelin", 1, 3),
            (GoalActivityKind.ItemConnected, GoalItemKind.Project, "Zeppelin", null, null),
            (GoalActivityKind.ItemConnected, GoalItemKind.Goal, "Installs", null, null),
        ], await ItemEntriesAsync(_lina));
        Assert.Equal(["Launches", null, null, null, "Installs"], (await ItemEntriesAsync(_omar)).Select(entry => entry.Name));
        Assert.Equal([GoalActivityKind.Made], (await Goals(_lina).GetActivityAsync(installs, Ct)).Select(entry => entry.Kind));
        foreach (TestWorkspace.Member member in new[] { _lina, _mona })
        {
            foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
                Assert.Empty(await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct));
        }
    }

    [Fact]
    public async Task Unreadable_items_are_named_only_by_kind_and_team_and_a_reader_asks_for_access_from_the_goal()
    {
        long board = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board only", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => RequestAsync(_omar, AccessItem.OfProject(_zeppelin)));
        foreach (GoalItem item in new[] { Project(_zeppelin), Project(_release), Portfolio(board), SubGoal(await MakeGoalAsync("Installs")) })
            await ConnectAsync(_mona, In(_growth, item));

        await RequestAsync(_omar, AccessItem.OfProject(_zeppelin));

        Assert.Equal((1, true), await SeenWorkAsync(_omar));
        Assert.Equal([new HiddenItemRow(AccessItem.OfProject(_zeppelin), "Art", IsRequested: true), new HiddenItemRow(AccessItem.OfPortfolio(board), "Art", IsRequested: false)],
            await Requests(_omar).GetHiddenGoalItemsAsync(_growth, Ct));
        Assert.Empty(await Requests(_mona).GetHiddenGoalItemsAsync(_growth, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Requests(_omar).GetHiddenGoalItemsAsync(TestWorkspace.UNKNOWN_ID, Ct));
        InboxItemView asked = Assert.Single(await _workspace.Server.Api<IInboxService>(_lina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct));
        await Requests(_lina).GrantAsync(asked.AccessRequest!.Id, Ct);
        Assert.Equal((2, true), await SeenWorkAsync(_omar));
    }

    [Fact]
    public async Task An_archived_project_stays_a_deleted_one_leaves_and_returns_and_a_portfolio_deleted_for_good_is_gone()
    {
        await ConnectAsync(_mona, In(_growth, Project(_release)));
        await ConnectAsync(_mona, In(_growth, Portfolio(_launches)));
        await WeighAsync(_mona, (Project(_release), 4));

        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _release, IsArchived = true }, Ct);
        await Portfolios(_lina).DeletePortfolioAsync(_launches, Ct);

        ConnectedWorkRow archived = Assert.Single((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Work);
        Assert.Equal((Project(_release), true, 4), (archived.Item, archived.IsArchived, archived.Weight));
        await Deletions(_lina).DeleteProjectAsync(_release, Ct);
        Assert.Equal((0, false), await SeenWorkAsync(_omar));
        await Deletions(_workspace.Admin).RestoreAsync(Deleted(_release), Ct);
        Assert.Equal((1, false), await SeenWorkAsync(_omar));
        await Deletions(_lina).DeleteProjectAsync(_release, Ct);
        await Deletions(_workspace.Admin).PurgeAsync(Deleted(_release), Ct);

        Assert.Equal((0, false), await SeenWorkAsync(_omar));
        Assert.Equal([(GoalItemKind.Project, null), (GoalItemKind.Portfolio, null), (GoalItemKind.Project, (string?)null)], (await ItemEntriesAsync(_lina)).Select(entry => (entry.Item, entry.Name)));
    }

    [Fact]
    public async Task A_goals_page_hears_of_what_is_connected_to_it_and_of_changes_to_it()
    {
        long installs = await MakeGoalAsync("Installs");
        await AssertReachesAsync(_growth, () => ConnectAsync(_mona, In(_growth, SubGoal(installs))));
        await AssertReachesAsync(installs, () => DisconnectAsync(_mona, In(_growth, SubGoal(installs))));
        await AssertReachesAsync(installs, () => ConnectAsync(_mona, In(_growth, SubGoal(installs))));
        await AssertReachesAsync(_growth, () => Goals(_mona).RenameAsync(new GoalNameForm { GoalId = installs, Name = "More installs" }, Ct));
        await AssertReachesAsync(installs, () => Goals(_mona).RenameAsync(new GoalNameForm { GoalId = _growth, Name = "Grow" }, Ct));
        await ConnectAsync(_mona, In(_growth, Project(_zeppelin)));
        await ConnectAsync(_mona, In(_growth, Portfolio(_launches)));
        await AssertReachesAsync(_growth, () => RequestAsync(_omar, AccessItem.OfProject(_zeppelin)));
        await AssertReachesAsync(_growth, () => Projects(_mona).SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _zeppelin, Visibility = ItemVisibility.Public }, Ct));
        await AssertReachesAsync(_growth, () => Portfolios(_mona).RenameAsync(new PortfolioNameForm { PortfolioId = _launches, Name = "All launches" }, Ct));
        await AssertReachesAsync(_growth, () => Portfolios(_lina).DeletePortfolioAsync(_launches, Ct));
        await AssertReachesAsync(_growth, () => Deletions(_lina).DeleteProjectAsync(_zeppelin, Ct));
        await AssertReachesAsync(_growth, () => Deletions(_workspace.Admin).RestoreAsync(Deleted(_zeppelin), Ct));
    }

    [Fact]
    public async Task An_agent_connects_nothing_whatever_its_person_may_do()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long studio = await workspace.CreateTeamAsync("Studio");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        long project = await lead.CreateProjectAsync("Spring release", studio);
        long goal = await workspace.Server.Api<IGoalService>(lead.Browser).CreateGoalAsync(New("Growth", studio), Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        CallToolResult refused = await agent.CallToolAsync("test_connect_project_to_goal", new Dictionary<string, object?> { ["goalId"] = goal, ["projectId"] = project }, cancellationToken: Ct);

        Assert.Equal("Refused: GoalChangeNotForAgents.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        Assert.Empty((await workspace.Server.Api<IGoalConnectionService>(lead.Browser).GetConnectionsAsync(goal, Ct)).Work);
    }

    private static GoalItem SubGoal(long id) => new(GoalItemKind.Goal, id);

    private static GoalItem Project(long id) => new(GoalItemKind.Project, id);

    private static GoalItem Portfolio(long id) => new(GoalItemKind.Portfolio, id);

    private static GoalItemForm In(long goalId, GoalItem item) => new() { GoalId = goalId, Kind = item.Kind, ItemId = item.Id };

    private static DeletedItemForm Deleted(long projectId) => new() { Kind = DeletedKind.Project, Id = projectId };

    private static NewGoalForm New(string name, long? teamId) =>
        new() { Name = name, TeamId = teamId, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1) };

    /// <summary>Fails unless <paramref name="change" /> reaches Omar, who watches the goal's page.</summary>
    private async Task AssertReachesAsync(long goalId, Func<Task> change)
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, goalId), signal.SignalAsync);
        await change();
        await signal.WaitAsync();
    }

    private Task<long> MakeGoalAsync(string name) => Goals(_lina).CreateGoalAsync(New(name, _art), Ct);

    private Task ConnectAsync(TestWorkspace.Member member, GoalItemForm form) => Connections(member).ConnectAsync(form, Ct);

    private Task DisconnectAsync(TestWorkspace.Member member, GoalItemForm form) => Connections(member).DisconnectAsync(form, Ct);

    /// <summary>Sets the weight of an item connected to Growth.</summary>
    private Task WeighAsync(TestWorkspace.Member member, (GoalItem Item, int Weight) change) =>
        Connections(member).SetWeightAsync(new GoalItemWeightForm { GoalId = _growth, Kind = change.Item.Kind, ItemId = change.Item.Id, Weight = change.Weight }, Ct);

    /// <summary>How many projects and portfolios connected to Growth a member sees, and whether they are told more are hidden.</summary>
    private async Task<(int Count, bool HasHidden)> SeenWorkAsync(TestWorkspace.Member member)
    {
        GoalConnections seen = await Connections(member).GetConnectionsAsync(_growth, Ct);
        return (seen.Work.Count, seen.HasHiddenItems);
    }

    /// <summary>What Growth's activity tells a member of connected items, the newest first.</summary>
    private async Task<IReadOnlyList<(GoalActivityKind Kind, GoalItemKind Item, string? Name, int? From, int? To)>> ItemEntriesAsync(TestWorkspace.Member member) =>
        (await Goals(member).GetActivityAsync(_growth, Ct)).Where(entry => entry.ItemKind is not null)
        .Select(entry => (entry.Kind, entry.ItemKind!.Value, entry.ItemName, entry.FromWeight, entry.ToWeight)).ToList();

    private Task RequestAsync(TestWorkspace.Member member, AccessItem item) => Requests(member).RequestAsync(new AccessRequestForm { Kind = item.Kind, ItemId = item.Id }, Ct);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private IGoalConnectionService Connections(TestWorkspace.Member member) => _workspace.Server.Api<IGoalConnectionService>(member.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member member) => _workspace.Server.Api<IPortfolioService>(member.Browser);

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(member.Browser);

    private IAccessRequestService Requests(TestWorkspace.Member member) => _workspace.Server.Api<IAccessRequestService>(member.Browser);

    private IDeletionService Deletions(TestWorkspace.Member member) => _workspace.Server.Api<IDeletionService>(member.Browser);
}
