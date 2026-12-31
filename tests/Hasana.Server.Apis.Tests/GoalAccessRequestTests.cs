using System.Net;
using Hasana.Application.AccessRequests;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Access requests for Private goals from the banner of Growth, a Public Organisation goal: Sara leads Studio, which has no team above it, Lina leads Art under it, Dina
///     dispatches for Art and Omar belongs to no team. Under Growth sit Runway, a Private goal of Art, and Cash, a Private Organisation goal.
/// </summary>
public sealed class GoalAccessRequestTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _growth;
    private long _runway;
    private long _cash;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (_art, TeamRole.Dispatcher));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _growth = await MakeAsync("Growth", (null, ItemVisibility.Public));
        _runway = await MakeAsync("Runway", (_art, ItemVisibility.Private));
        _cash = await MakeAsync("Cash", (null, ItemVisibility.Private));
        foreach (long subgoal in new[] { _runway, _cash })
            await _workspace.Server.Api<IGoalConnectionService>(_sara.Browser).ConnectAsync(new GoalItemForm { GoalId = _growth, Kind = GoalItemKind.Goal, ItemId = subgoal }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_banner_names_a_Private_goal_only_by_its_team_or_as_the_Organisations_and_lets_its_reader_ask_for_it()
    {
        await RequestAsync(_omar, _cash);

        Assert.Equal([new HiddenItemRow(AccessItem.OfGoal(_runway), "Art", IsRequested: false), new HiddenItemRow(AccessItem.OfGoal(_cash), null, IsRequested: true)],
            await Requests(_omar).GetHiddenGoalItemsAsync(_growth, Ct));
        Assert.Equal([_cash], (await Requests(_lina).GetHiddenGoalItemsAsync(_growth, Ct)).Select(row => row.Item.Id));
        Assert.Empty(await Requests(_sara).GetHiddenGoalItemsAsync(_growth, Ct));
    }

    [Fact]
    public async Task A_request_for_a_teams_goal_goes_to_its_own_lead_and_Dispatchers_and_the_first_answer_wins()
    {
        await RequestAsync(_omar, _runway);
        InboxItemView asked = await AskedAsync(_lina);

        await Requests(_dina).GrantAsync(asked.AccessRequest!.Id, Ct);

        Assert.Equal(("Omar Haddad asks for access to the goal Runway", 1, 1, 0, 0), (Plain(asked.Text), await ToldAsync(_lina), await ToldAsync(_dina), await ToldAsync(_sara), await ToldAsync(_workspace.Admin)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestClosed, () => DeclineAsync(_lina, asked));
        GoalDetail read = await Goals(_omar).GetGoalAsync(_runway, Ct);
        Assert.Equal(("Omar Haddad", false), (Assert.Single(read.Members).Name, read.CanEdit));
        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.AccessGranted, "Dina Sabbagh gave you access to the goal Runway", (long?)_runway), (told.Kind, Plain(told.Text), told.GoalId));
        Assert.Equal([(GoalActivityKind.Made, (string?)null)], (await Goals(_lina).GetActivityAsync(_runway, Ct)).Select(entry => (entry.Kind, entry.ItemName)));
    }

    [Fact]
    public async Task A_request_for_a_goal_of_a_team_with_no_lead_goes_to_the_nearest_lead_above()
    {
        long props = await _workspace.CreateTeamAsync("Props", _studio);
        long chairs = await MakeAsync("Chairs", (props, ItemVisibility.Private));
        await _workspace.Server.Api<IGoalConnectionService>(_sara.Browser).ConnectAsync(new GoalItemForm { GoalId = _growth, Kind = GoalItemKind.Goal, ItemId = chairs }, Ct);

        await RequestAsync(_omar, chairs);

        Assert.Equal((1, 0, 0), (await ToldAsync(_sara), await ToldAsync(_lina), await ToldAsync(_workspace.Admin)));
    }

    [Fact]
    public async Task A_request_for_an_Organisation_goal_goes_to_the_workspace_admins_alone()
    {
        TestWorkspace.Member second = await _workspace.AddAdminAsync("Rami Aziz");
        await RequestAsync(_omar, _cash);
        InboxItemView asked = await AskedAsync(_workspace.Admin);
        Assert.Equal((1, 1, 0), (await ToldAsync(_workspace.Admin), await ToldAsync(second), await ToldAsync(_sara)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAccessRequest, () => Requests(_sara).GrantAsync(asked.AccessRequest!.Id, Ct));

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => DeclineAsync(_workspace.Admin, asked)), TestWorkspace.OutcomeAsync(() => DeclineAsync(second, asked)));

        Assert.Equal([null, Refusal.AccessRequestClosed], outcomes.OrderBy(outcome => outcome.HasValue));
        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.EndsWith("declined your request for access to a private Organisation goal", Plain(told.Text));
        Assert.Null(told.GoalId);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_omar).GetGoalAsync(_cash, Ct));
    }

    [Fact]
    public async Task A_goal_that_no_readable_goal_lists_is_unknown_and_a_readable_one_needs_no_request()
    {
        long unlisted = await MakeAsync("Vault", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => RequestAsync(_omar, unlisted));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => RequestAsync(_omar, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessNotNeeded, () => RequestAsync(_lina, _runway));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessNotNeeded, () => RequestAsync(_omar, _growth));
        await RequestAsync(_omar, _runway);
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestAlreadyOpen, () => RequestAsync(_omar, _runway));
        await Goals(_sara).SetVisibilityAsync(new GoalVisibilityForm { GoalId = _growth, Visibility = ItemVisibility.Private }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => RequestAsync(_omar, _cash));
    }

    [Theory]
    [InlineData("public")]
    [InlineData("member")]
    [InlineData("owner")]
    [InlineData("team")]
    public async Task An_open_request_ends_by_itself_once_its_requester_can_read_the_goal(string change)
    {
        if (change == "owner")
            await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = await _workspace.CreateTeamAsync("Air", _studio), PersonId = _omar.Id, Role = TeamRole.Member }, Ct);

        long goal = change == "owner" ? _cash : _runway;
        TestWorkspace.Member answerer = change == "owner" ? _workspace.Admin : _lina;
        await RequestAsync(_omar, goal);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(answerer.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, answerer.Id), signal.SignalAsync);

        await (change switch
        {
            "public" => Goals(_lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = goal, Visibility = ItemVisibility.Public }, Ct),
            "member" => Goals(_lina).AddMemberAsync(new GoalMemberForm { GoalId = goal, PersonId = _omar.Id }, Ct),
            "owner" => Goals(_sara).SetOwnerAsync(new GoalOwnerForm { GoalId = goal, PersonId = _omar.Id }, Ct),
            _ => _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _omar.Id, Role = TeamRole.Member }, Ct),
        });

        await signal.WaitAsync();
        InboxItemView asked = await AskedAsync(answerer);
        Assert.Equal((AccessRequestState.NoLongerNeeded, false), (asked.AccessRequest!.State, asked.IsNew));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestClosed, () => Requests(answerer).GrantAsync(asked.AccessRequest.Id, Ct));
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.AccessGranted));
    }

    [Fact]
    public async Task Asking_for_a_goal_while_it_becomes_Public_leaves_no_request_open()
    {
        await _workspace.WhileHeldAsync($"UPDATE goals SET visibility = {(int)ItemVisibility.Public} WHERE id = {_runway}",
            () => TestWorkspace.AssertRefusedAsync(Refusal.AccessNotNeeded, () => RequestAsync(_omar, _runway)));

        Assert.Equal(0, await ToldAsync(_lina));
    }

    [Fact]
    public async Task Asking_and_answering_reach_the_goal_the_requester_watches()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, _growth), signal.SignalAsync);

        await RequestAsync(_omar, _runway);
        await signal.WaitAsync();
        await signal.DrainAsync();
        await DeclineAsync(_lina, await AskedAsync(_lina));

        await signal.WaitAsync();
        Assert.All(await Requests(_omar).GetHiddenGoalItemsAsync(_growth, Ct), row => Assert.False(row.IsRequested));
    }

    [Fact]
    public async Task An_agent_token_neither_asks_for_a_goal_nor_answers_a_request_for_one()
    {
        await RequestAsync(_omar, _runway);
        long requestId = (await AskedAsync(_lina)).AccessRequest!.Id;
        AgentClientCalls.Connected agent = await _workspace.Server.Agents.ConnectAsync(_lina.Browser);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        HttpStatusCode[] answers =
        [
            (await bearer.PostAsJsonAsync("/api/app/AccessRequestService/Request", new { Kind = AccessItemKind.Goal, ItemId = _cash }, Ct)).StatusCode,
            (await bearer.PostAsJsonAsync("/api/app/AccessRequestService/Grant", requestId, Ct)).StatusCode,
        ];

        Assert.All(answers, status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        Assert.Equal(AccessRequestState.Open, (await AskedAsync(_lina)).AccessRequest!.State);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    /// <summary>Has Sara make a goal of a team, or of the Organisation when it is null.</summary>
    private Task<long> MakeAsync(string name, (long? TeamId, ItemVisibility Visibility) place) =>
        Goals(_sara).CreateGoalAsync(new NewGoalForm { Name = name, TeamId = place.TeamId, Visibility = place.Visibility, Period = PERIOD }, Ct);

    private Task RequestAsync(TestWorkspace.Member member, long goalId) => Requests(member).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Goal, ItemId = goalId }, Ct);

    private Task DeclineAsync(TestWorkspace.Member member, InboxItemView asked) => Requests(member).DeclineAsync(new AccessDeclineForm { RequestId = asked.AccessRequest!.Id }, Ct);

    /// <summary>What told <paramref name="recipient" /> of Omar's request.</summary>
    private async Task<InboxItemView> AskedAsync(TestWorkspace.Member recipient) => Assert.Single(await AllAskedAsync(recipient));

    /// <summary>How often <paramref name="recipient" /> was told of a request of Omar's.</summary>
    private async Task<int> ToldAsync(TestWorkspace.Member recipient) => (await AllAskedAsync(recipient)).Count;

    private async Task<IReadOnlyList<InboxItemView>> AllAskedAsync(TestWorkspace.Member recipient) =>
        (await Inbox(recipient).GetItemsAsync(InboxQueue.TeamIntake, Ct)).Where(item => item.Kind == NoticeKind.AccessRequested && item.Actor.Id == _omar.Id).ToList();

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private IAccessRequestService Requests(TestWorkspace.Member member) => _workspace.Server.Api<IAccessRequestService>(member.Browser);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);
}
