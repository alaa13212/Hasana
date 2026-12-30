using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Who reads a Private goal: Sara leads Studio, which has no team above it, Lina leads Art under it with Mona as a member and Gina as a guest, Huda leads Air beside
///     Art, and Omar belongs to no team. Runway is a Private goal of Art that Lina owns.
/// </summary>
public sealed class PrivateGoalTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _gina = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _air;
    private long _runway;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        _air = await _workspace.CreateTeamAsync("Air", studio);
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _gina = await _workspace.AddPersonToAsync("Gina Aziz", (_art, TeamRole.Guest));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_air, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _runway = await Goals(_lina).CreateGoalAsync(NewPrivate("Runway", _art), Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_teams_Private_goal_is_read_by_admins_and_whoever_may_change_it_and_is_unknown_to_others()
    {
        foreach (TestWorkspace.Member reader in new[] { _workspace.Admin, _sara, _lina, _mona })
        {
            Assert.Equal(("Runway", ItemVisibility.Private), await SeenAsync(reader, _runway));
            Assert.Equal([_runway], await ListedAsync(reader, _art));
        }

        foreach (TestWorkspace.Member other in new[] { _gina, _huda, _omar })
            await AssertUnknownAsync(other);
    }

    [Fact]
    public async Task A_Private_Organisation_goal_is_read_by_admins_leads_with_no_team_above_and_its_owner()
    {
        long cash = await Goals(_workspace.Admin).CreateGoalAsync(NewPrivate("Cash", null), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_mona).GetGoalAsync(cash, Ct));
        await Goals(_workspace.Admin).SetOwnerAsync(new GoalOwnerForm { GoalId = cash, PersonId = _mona.Id }, Ct);

        foreach (TestWorkspace.Member reader in new[] { _workspace.Admin, _sara, _mona })
            Assert.Contains(cash, await ListedAsync(reader, null));

        Assert.Equal(["Cash"], (await Goals(_mona).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine }, Ct)).Goals.Select(row => row.Goal.Name));
        Assert.False((await Goals(_mona).GetGoalAsync(cash, Ct)).CanEdit);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_lina).GetGoalAsync(cash, Ct));
        Assert.DoesNotContain(cash, await ListedAsync(_lina, null));
    }

    [Fact]
    public async Task A_Goal_member_is_told_and_only_reads_the_goal_until_they_are_removed()
    {
        await AddAsync(_mona, _omar);
        await AddAsync(_mona, _omar);

        GoalDetail read = await Goals(_omar).GetGoalAsync(_runway, Ct);
        Assert.Equal(("Omar Haddad", false), (Assert.Single(read.Members).Name, read.CanEdit));
        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.AddedToGoal, "Mona Al-Saud added you to the goal Runway", (long?)_runway), (told.Kind, Plain(told.Text), told.GoalId));
        foreach (Func<Task> change in ChangesBy(_omar))
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, change);

        await Goals(_mona).RemoveMemberAsync(new GoalMemberForm { GoalId = _runway, PersonId = _omar.Id }, Ct);

        await AssertUnknownAsync(_omar);
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_Goal_member_reads_nothing_connected_to_the_goal_by_that_alone()
    {
        long zeppelin = await _mona.CreateProjectAsync("Zeppelin", (_art, ItemVisibility.Private));
        long hiring = await Goals(_lina).CreateGoalAsync(NewPrivate("Hiring", _art), Ct);
        await ConnectAsync(new GoalItem(GoalItemKind.Project, zeppelin));
        await ConnectAsync(new GoalItem(GoalItemKind.Goal, hiring));

        await AddAsync(_lina, _omar);

        GoalConnections seen = await Connections(_omar).GetConnectionsAsync(_runway, Ct);
        Assert.Empty(seen.Subgoals);
        Assert.Empty(seen.Work);
        Assert.Equal((true, true), (seen.HasHiddenGoals, seen.HasHiddenWork));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_omar).GetGoalAsync(hiring, Ct));
    }

    [Fact]
    public async Task People_a_goal_is_shared_with_from_the_start_become_its_members_and_are_told()
    {
        NewGoalForm form = NewPrivate("Hiring", _art);
        form.MemberIds = [_omar.Id, _huda.Id, _omar.Id];

        long hiring = await Goals(_lina).CreateGoalAsync(form, Ct);

        Assert.Equal(["Huda Karim", "Omar Haddad"], (await Goals(_omar).GetGoalAsync(hiring, Ct)).Members.Select(member => member.Name));
        Assert.Equal((1, 1), (await _workspace.ToldAsync(_omar, NoticeKind.AddedToGoal), await _workspace.ToldAsync(_huda, NoticeKind.AddedToGoal)));
        form.MemberIds = [TestWorkspace.UNKNOWN_ID];
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Goals(_lina).CreateGoalAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Goals(_lina).AddMemberAsync(new GoalMemberForm { GoalId = _runway, PersonId = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Fact]
    public async Task A_sub_goal_shared_with_its_parents_members_leaves_out_who_was_deactivated_since()
    {
        await AddAsync(_lina, _omar);
        await AddAsync(_lina, _huda);
        IReadOnlyList<long> memberIds = (await Goals(_lina).GetGoalAsync(_runway, Ct)).Members.Select(member => member.Id).ToList();
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);
        NewGoalForm form = NewPrivate("Hiring", _art);
        (form.ParentId, form.MemberIds) = (_runway, memberIds);

        long hiring = await Goals(_lina).CreateGoalAsync(form, Ct);

        GoalDetail made = await Goals(_huda).GetGoalAsync(hiring, Ct);
        Assert.Equal((ItemVisibility.Private, "Huda Karim"), (made.Visibility, Assert.Single(made.Members).Name));
        Assert.Equal([hiring], (await Connections(_lina).GetConnectionsAsync(_runway, Ct)).Subgoals.Select(row => row.Goal.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_gina).GetGoalAsync(hiring, Ct));
        form.MemberIds = [TestWorkspace.UNKNOWN_ID];
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Goals(_lina).CreateGoalAsync(form, Ct));
    }

    [Fact]
    public async Task The_owner_of_a_Private_goal_becomes_a_member_of_a_Private_sub_goal_they_could_not_read_otherwise()
    {
        long cash = await Goals(_workspace.Admin).CreateGoalAsync(NewPrivate("Cash", null), Ct);
        await Goals(_workspace.Admin).SetOwnerAsync(new GoalOwnerForm { GoalId = cash, PersonId = _mona.Id }, Ct);
        await Goals(_workspace.Admin).AddMemberAsync(new GoalMemberForm { GoalId = cash, PersonId = _omar.Id }, Ct);
        NewGoalForm form = NewPrivate("Costs", null);
        (form.ParentId, form.MemberIds) = (cash, [_omar.Id]);

        long costs = await Goals(_workspace.Admin).CreateGoalAsync(form, Ct);

        Assert.Equal(["Mona Al-Saud", "Omar Haddad"], (await Goals(_mona).GetGoalAsync(costs, Ct)).Members.Select(member => member.Name));
        Assert.Equal((1, 2), (await _workspace.ToldAsync(_mona, NoticeKind.AddedToGoal), await _workspace.ToldAsync(_omar, NoticeKind.AddedToGoal)));
        form.Visibility = ItemVisibility.Public;
        long open = await Goals(_workspace.Admin).CreateGoalAsync(form, Ct);
        Assert.Equal(["Omar Haddad"], (await Goals(_mona).GetGoalAsync(open, Ct)).Members.Select(member => member.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_owner_of_the_parent_is_not_added_to_a_sub_goal_they_read_already_or_under_a_Public_one(bool isTeamGoal)
    {
        long parent = _runway;
        if (!isTeamGoal)
        {
            parent = await Goals(_workspace.Admin).CreateGoalAsync(new NewGoalForm { Name = "Growth", Period = PERIOD }, Ct);
            await Goals(_workspace.Admin).SetOwnerAsync(new GoalOwnerForm { GoalId = parent, PersonId = _mona.Id }, Ct);
        }

        NewGoalForm form = NewPrivate("Hiring", isTeamGoal ? _art : null);
        form.ParentId = parent;
        long hiring = await Goals(isTeamGoal ? _sara : _workspace.Admin).CreateGoalAsync(form, Ct);

        Assert.Empty((await Goals(_workspace.Admin).GetGoalAsync(hiring, Ct)).Members);
        Assert.Equal((0, 0), (await _workspace.ToldAsync(_lina, NoticeKind.AddedToGoal), await _workspace.ToldAsync(_mona, NoticeKind.AddedToGoal)));
    }

    [Fact]
    public async Task Goal_activity_tells_of_a_changed_visibility_and_not_of_members()
    {
        await SetVisibilityAsync(ItemVisibility.Public);
        await SetVisibilityAsync(ItemVisibility.Public);
        await AddAsync(_mona, _omar);
        await SetVisibilityAsync(ItemVisibility.Private);

        Assert.Equal(
        [
            (GoalActivityKind.VisibilityChanged, ItemVisibility.Public, ItemVisibility.Private),
            (GoalActivityKind.VisibilityChanged, ItemVisibility.Private, ItemVisibility.Public),
            (GoalActivityKind.Made, (ItemVisibility?)null, (ItemVisibility?)null),
        ], (await Goals(_omar).GetActivityAsync(_runway, Ct)).Select(entry => (entry.Kind, entry.FromVisibility, entry.ToVisibility)));
    }

    [Fact]
    public async Task A_Private_goal_is_named_nowhere_to_whoever_may_not_read_it()
    {
        long growth = await MakeAirGoalAsync("Growth");
        await SetVisibilityAsync(ItemVisibility.Public);
        await ConnectAsync(_huda, (growth, _runway));
        await SetVisibilityAsync(ItemVisibility.Private);

        GoalConnections seen = await Connections(_huda).GetConnectionsAsync(growth, Ct);
        GoalActivityView connected = (await Goals(_huda).GetActivityAsync(growth, Ct))[0];

        Assert.Empty(seen.Subgoals);
        Assert.Equal((true, false), (seen.HasHiddenGoals, seen.HasHiddenWork));
        Assert.Equal((GoalActivityKind.ItemConnected, (string?)null), (connected.Kind, connected.ItemName));
        Assert.DoesNotContain(_runway, (await Connections(_huda).GetChoicesAsync(growth, GoalChoiceKind.Goal, Ct)).Select(choice => choice.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Connections(_huda).DisconnectAsync(new GoalItemForm { GoalId = growth, Kind = GoalItemKind.Goal, ItemId = _runway }, Ct));
        Assert.Equal(["Growth"], (await Connections(_mona).GetConnectionsAsync(_runway, Ct)).Parents.Select(goal => goal.Name));
        await Goals(_huda).SetVisibilityAsync(new GoalVisibilityForm { GoalId = growth, Visibility = ItemVisibility.Private }, Ct);
        Assert.Empty((await Connections(_mona).GetConnectionsAsync(_runway, Ct)).Parents);
    }

    [Fact]
    public async Task A_circle_is_named_only_to_whoever_may_read_every_goal_on_it_and_is_never_saved()
    {
        long growth = await MakeAirGoalAsync("Growth");
        long revenue = await MakeAirGoalAsync("Revenue");
        long sales = await MakeAirGoalAsync("Sales");
        await ConnectAsync(_sara, (revenue, _runway));
        await ConnectAsync(_sara, (_runway, growth));

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalNotConnectable, () => ConnectAsync(_huda, (growth, revenue)));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalCycle, () => ConnectAsync(_sara, (growth, revenue)));
        Assert.Equal([sales], await OfferedAsync());

        await ConnectAsync(_huda, (revenue, sales));
        await ConnectAsync(_huda, (sales, growth));

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalCycle, () => ConnectAsync(_huda, (growth, revenue)));
        Assert.Empty(await OfferedAsync());
        GoalConnections seen = await Connections(_sara).GetConnectionsAsync(growth, Ct);
        Assert.Equal((0, false), (seen.Subgoals.Count, seen.HasHiddenGoals));

        async Task<IEnumerable<long>> OfferedAsync() => (await Connections(_huda).GetChoicesAsync(growth, GoalChoiceKind.Goal, Ct)).Select(choice => choice.Id).Intersect([growth, revenue, sales, _runway]);
    }

    [Fact]
    public async Task A_notice_about_a_goal_leaves_the_Inbox_of_whoever_may_no_longer_read_it()
    {
        await SetVisibilityAsync(ItemVisibility.Public);
        await Goals(_mona).DescribeAsync(new GoalDescriptionForm { GoalId = _runway, Description = $"@[Omar](hasana:person/{_omar.Id})", IsLeaving = true }, Ct);
        int before = (await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct)).Count;

        await SetVisibilityAsync(ItemVisibility.Private);

        Assert.Equal((1, 0), (before, (await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct)).Count));
    }

    [Fact]
    public async Task Only_a_reader_hears_of_changes_to_a_Private_goal()
    {
        ChangeSignal reader = new();
        ChangeSignal other = new();
        LiveItem runway = new(LiveItemKind.Goal, _runway);
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(runway, reader.SignalAsync);
        await using IAsyncDisposable refused = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(runway, other.SignalAsync);

        await Goals(_lina).RenameAsync(new GoalNameForm { GoalId = _runway, Name = "Cash runway" }, Ct);

        await reader.WaitAsync();
        await other.AssertNoneAsync();
    }

    [Theory]
    [InlineData("member")]
    [InlineData("visibility")]
    [InlineData("team")]
    public async Task Coming_to_read_a_goal_reaches_the_lists_of_goals_and_the_page_of_one_it_sits_under(string change)
    {
        long growth = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Growth", TeamId = _art, Period = PERIOD }, Ct);
        await ConnectAsync(_lina, (growth, _runway));
        ChangeSignal list = new();
        ChangeSignal page = new();
        await using IAsyncDisposable listWatch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.GoalList, list.SignalAsync);
        await using IAsyncDisposable pageWatch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, growth), page.SignalAsync);

        await (change switch
        {
            "member" => AddAsync(_mona, _omar),
            "visibility" => SetVisibilityAsync(ItemVisibility.Public),
            _ => _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _omar.Id, Role = TeamRole.Member }, Ct),
        });

        await list.WaitAsync();
        await page.WaitAsync();
        Assert.Equal(["Runway"], (await Connections(_omar).GetConnectionsAsync(growth, Ct)).Subgoals.Select(row => row.Goal.Name));
    }

    private static NewGoalForm NewPrivate(string name, long? teamId) => new() { Name = name, TeamId = teamId, Period = PERIOD, Visibility = ItemVisibility.Private };

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    /// <summary>Fails unless Runway is to <paramref name="member" /> as a goal that does not exist, whatever they ask of it.</summary>
    private async Task AssertUnknownAsync(TestWorkspace.Member member)
    {
        Func<Task>[] calls =
        [
            () => Goals(member).GetGoalAsync(_runway, Ct),
            () => Goals(member).GetActivityAsync(_runway, Ct),
            () => Connections(member).GetConnectionsAsync(_runway, Ct),
            () => _workspace.Server.Api<IGoalProgressService>(member.Browser).GetProgressAsync(_runway, Ct),
            .. ChangesBy(member),
        ];
        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, call);

        Assert.Empty(await ListedAsync(member, _art));
    }

    /// <summary>Changes only whoever may change Runway makes, tried by <paramref name="member" />.</summary>
    private Func<Task>[] ChangesBy(TestWorkspace.Member member) =>
    [
        () => Goals(member).RenameAsync(new GoalNameForm { GoalId = _runway, Name = "Taken" }, Ct),
        () => Goals(member).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _runway }, Ct),
        () => AddAsync(member, _huda),
        () => Goals(member).RemoveMemberAsync(new GoalMemberForm { GoalId = _runway, PersonId = member.Id }, Ct),
    ];

    private async Task<(string Name, ItemVisibility Visibility)> SeenAsync(TestWorkspace.Member member, long goalId)
    {
        GoalDetail goal = await Goals(member).GetGoalAsync(goalId, Ct);
        return (goal.Name, goal.Visibility);
    }

    /// <summary>The ids of the goals of a team, or of the Organisation when it is null, as <paramref name="member" /> sees their list.</summary>
    private async Task<IEnumerable<long>> ListedAsync(TestWorkspace.Member member, long? teamId) =>
        (await Goals(member).GetGoalsAsync(new GoalsQuery { Scope = teamId is null ? GoalScope.Organisation : GoalScope.Team, TeamId = teamId }, Ct)).Goals.Select(row => row.Goal.Id);

    private Task AddAsync(TestWorkspace.Member member, TestWorkspace.Member added) => Goals(member).AddMemberAsync(new GoalMemberForm { GoalId = _runway, PersonId = added.Id }, Ct);

    private Task SetVisibilityAsync(ItemVisibility visibility) => Goals(_mona).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _runway, Visibility = visibility }, Ct);

    /// <summary>Connects <paramref name="item" /> to Runway.</summary>
    private Task ConnectAsync(GoalItem item) => Connections(_lina).ConnectAsync(new GoalItemForm { GoalId = _runway, Kind = item.Kind, ItemId = item.Id }, Ct);

    private Task<long> MakeAirGoalAsync(string name) => Goals(_huda).CreateGoalAsync(new NewGoalForm { Name = name, TeamId = _air, Period = PERIOD }, Ct);

    /// <summary>Connects one goal under another.</summary>
    private Task ConnectAsync(TestWorkspace.Member member, (long GoalId, long SubgoalId) nesting) =>
        Connections(member).ConnectAsync(new GoalItemForm { GoalId = nesting.GoalId, Kind = GoalItemKind.Goal, ItemId = nesting.SubgoalId }, Ct);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private IGoalConnectionService Connections(TestWorkspace.Member member) => _workspace.Server.Api<IGoalConnectionService>(member.Browser);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
