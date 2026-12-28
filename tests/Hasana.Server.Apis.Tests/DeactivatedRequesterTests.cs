using Hasana.Application.AccessRequests;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Access requests of Omar, whom the workspace admin deactivates while his old session still works: he asks from the banner of Growth, a Public Organisation goal
///     that lists a Private project, portfolio and goal of Art, which Lina leads and Dina dispatches for.
/// </summary>
public sealed class DeactivatedRequesterTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _growth;
    private Dictionary<AccessItemKind, long> _items = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        long art = await _workspace.CreateTeamAsync("Art", studio);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (art, TeamRole.Dispatcher));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        IGoalService goals = _workspace.Server.Api<IGoalService>(sara.Browser);
        _growth = await goals.CreateGoalAsync(new NewGoalForm { Name = "Growth", Visibility = ItemVisibility.Public, Period = PERIOD }, Ct);
        _items = new()
        {
            [AccessItemKind.Project] = await _lina.CreateProjectAsync("Zeppelin", (art, ItemVisibility.Private)),
            [AccessItemKind.Portfolio] = await _workspace.Server.Api<IPortfolioService>(_lina.Browser)
                .CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = art, Visibility = ItemVisibility.Private }, Ct),
            [AccessItemKind.Goal] = await goals.CreateGoalAsync(new NewGoalForm { Name = "Runway", TeamId = art, Visibility = ItemVisibility.Private, Period = PERIOD }, Ct),
        };
        foreach ((AccessItemKind kind, long itemId) in _items)
            await _workspace.Server.Api<IGoalConnectionService>(sara.Browser).ConnectAsync(new GoalItemForm { GoalId = _growth, Kind = Enum.Parse<GoalItemKind>(kind.ToString()), ItemId = itemId }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Deactivating_a_person_closes_their_open_requests_for_everyone_asked()
    {
        foreach (AccessItemKind kind in _items.Keys)
            await RequestAsync(kind);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _lina.Id), signal.SignalAsync);

        await DeactivateAsync();

        await signal.WaitAsync();
        foreach (TestWorkspace.Member answerer in new[] { _lina, _dina })
        {
            IReadOnlyList<InboxItemView> asked = await AskedAsync(answerer);
            Assert.Equal(_items.Count, asked.Count);
            Assert.All(asked, item => Assert.Equal((AccessRequestState.NoLongerNeeded, false), (item.AccessRequest!.State, item.IsNew)));
        }

        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.AccessDeclined));
    }

    [Theory]
    [InlineData(AccessItemKind.Project)]
    [InlineData(AccessItemKind.Portfolio)]
    [InlineData(AccessItemKind.Goal)]
    public async Task An_open_request_of_a_deactivated_person_cannot_be_granted_but_can_be_declined(AccessItemKind kind)
    {
        await RequestAsync(kind);
        long requestId = await RequestIdAsync();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(person => person.Id == _omar.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, _workspace.Server.Clock.GetUtcNow()), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => GrantAsync(requestId));

        Assert.True(await IsHiddenAsync(kind));
        await DeclineAsync(requestId);
        Assert.Equal(AccessRequestState.Declined, await StateAsync());
    }

    [Theory]
    [InlineData(AccessItemKind.Project)]
    [InlineData(AccessItemKind.Portfolio)]
    [InlineData(AccessItemKind.Goal)]
    public async Task Granting_a_request_whose_requester_was_deactivated_just_before_adds_nobody(AccessItemKind kind)
    {
        await RequestAsync(kind);
        long requestId = await RequestIdAsync();

        Assert.Equal((null, Refusal.AccessRequestClosed), await _workspace.Server.InTurnAsync(OmarHeld(), (DeactivateAsync, () => GrantAsync(requestId))));

        Assert.Equal((AccessRequestState.NoLongerNeeded, true), (await StateAsync(), await IsHiddenAsync(kind)));
    }

    [Theory]
    [InlineData(AccessItemKind.Project)]
    [InlineData(AccessItemKind.Portfolio)]
    [InlineData(AccessItemKind.Goal)]
    public async Task A_request_granted_just_before_its_requester_is_deactivated_stays_granted(AccessItemKind kind)
    {
        await RequestAsync(kind);
        long requestId = await RequestIdAsync();

        Assert.Equal((null, null), await _workspace.Server.InTurnAsync(OmarHeld(), (() => GrantAsync(requestId), DeactivateAsync)));

        Assert.Equal((AccessRequestState.Granted, false), (await StateAsync(), await IsHiddenAsync(kind)));
    }

    [Fact]
    public async Task Granting_a_request_for_a_goal_does_not_hold_the_goal_while_it_waits_for_the_requester()
    {
        await RequestAsync(AccessItemKind.Goal);
        long requestId = await RequestIdAsync();
        RivalChange deactivating = new(OmarHeld(), db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM goals WHERE id = {_items[AccessItemKind.Goal]} FOR NO KEY UPDATE NOWAIT", Ct));

        await deactivating.GoFirstAsync(_workspace.Server, () => GrantAsync(requestId));

        Assert.Equal((AccessRequestState.Granted, false), (await StateAsync(), await IsHiddenAsync(AccessItemKind.Goal)));
    }

    [Fact]
    public async Task A_request_declined_just_before_its_requester_is_deactivated_stays_declined()
    {
        await RequestAsync(AccessItemKind.Project);
        long requestId = await RequestIdAsync();

        Assert.Equal((null, null), await _workspace.Server.InTurnAsync(OmarHeld(), (() => DeclineAsync(requestId), DeactivateAsync)));

        Assert.Equal(AccessRequestState.Declined, await StateAsync());
    }

    [Theory]
    [InlineData(AccessItemKind.Project)]
    [InlineData(AccessItemKind.Portfolio)]
    [InlineData(AccessItemKind.Goal)]
    public async Task A_deactivated_persons_old_session_cannot_ask(AccessItemKind kind)
    {
        await DeactivateAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => RequestAsync(kind));

        Assert.Empty(await AskedAsync(_lina));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asking_as_the_person_is_deactivated_leaves_no_request_open(bool isDeactivatedFirst)
    {
        Func<Task> ask = () => RequestAsync(AccessItemKind.Project);

        (Refusal?, Refusal?) outcomes = await _workspace.Server.InTurnAsync(OmarHeld(), isDeactivatedFirst ? (DeactivateAsync, ask) : (ask, DeactivateAsync));

        Assert.Equal((null, isDeactivatedFirst ? Refusal.PersonDeactivated : null), outcomes);
        Assert.DoesNotContain(await AskedAsync(_lina), item => item.IsNew || item.AccessRequest!.State == AccessRequestState.Open);
    }

    private FormattableString OmarHeld() => $"SELECT 1 FROM people WHERE id = {_omar.Id} FOR NO KEY UPDATE";

    private Task DeactivateAsync() => _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

    private Task RequestAsync(AccessItemKind kind) => Requests(_omar).RequestAsync(new AccessRequestForm { Kind = kind, ItemId = _items[kind] }, Ct);

    private Task GrantAsync(long requestId) => Requests(_lina).GrantAsync(requestId, Ct);

    private Task DeclineAsync(long requestId) => Requests(_lina).DeclineAsync(new AccessDeclineForm { RequestId = requestId }, Ct);

    private async Task<long> RequestIdAsync() => Assert.Single(await AskedAsync(_lina)).AccessRequest!.Id;

    private async Task<AccessRequestState> StateAsync() => Assert.Single(await AskedAsync(_lina)).AccessRequest!.State;

    /// <summary>Whether the banner of Growth still names the item of <paramref name="kind" /> to Omar's old session as one he may not read.</summary>
    private async Task<bool> IsHiddenAsync(AccessItemKind kind) =>
        (await Requests(_omar).GetHiddenGoalItemsAsync(_growth, Ct)).Any(row => row.Item == new AccessItem(kind, _items[kind]));

    private async Task<IReadOnlyList<InboxItemView>> AskedAsync(TestWorkspace.Member recipient) =>
        (await _workspace.Server.Api<IInboxService>(recipient.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct)).Where(item => item.Kind == NoticeKind.AccessRequested).ToList();

    private IAccessRequestService Requests(TestWorkspace.Member member) => _workspace.Server.Api<IAccessRequestService>(member.Browser);
}
