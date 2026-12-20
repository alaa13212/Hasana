using Hasana.Application.AccessRequests;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Access requests from the banner of Launches, a Public portfolio of Art under Studio: Sara leads Studio, Lina leads Art, Dina dispatches for Art and Mona
///     is a member of Art, whose Private project Zeppelin Launches lists beside the Public Spring release; Props, under Studio, has no lead; Omar belongs to no team.
/// </summary>
public sealed class AccessRequestTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _props;
    private long _zeppelin;
    private long _launches;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        long art = await _workspace.CreateTeamAsync("Art", studio);
        _props = await _workspace.CreateTeamAsync("Props", studio);
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (art, TeamRole.Dispatcher));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        long release = await _mona.CreateProjectAsync("Spring release", art);
        _zeppelin = await _mona.CreateProjectAsync("Zeppelin", (art, ItemVisibility.Private));
        _launches = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = art }, Ct);
        await Portfolios(_mona).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [_zeppelin, release] }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_banner_names_an_unreadable_item_only_as_a_private_project_of_its_team_and_the_rows_count_only_what_the_reader_may_read()
    {
        HiddenItemRow hidden = Assert.Single(await Requests(_omar).GetHiddenItemsAsync(_launches, Ct));
        PortfolioDetail seen = await Portfolios(_omar).GetPortfolioAsync(_launches, Ct);

        Assert.Equal(new HiddenItemRow(new AccessItem(AccessItemKind.Project, _zeppelin), "Art", IsRequested: false), hidden);
        Assert.Equal(["Spring release"], seen.Projects.Select(row => row.Name));
        Assert.Empty(await Requests(_mona).GetHiddenItemsAsync(_launches, Ct));
    }

    [Fact]
    public async Task A_request_goes_to_the_owning_teams_own_lead_and_Dispatchers_in_Team_intake_and_the_banner_shows_it_asked()
    {
        await RequestZeppelinAsync(_omar);

        Assert.Equal((1, 1, 0, 0), (await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested), await _workspace.ToldAsync(_dina, NoticeKind.AccessRequested),
            await _workspace.ToldAsync(_sara, NoticeKind.AccessRequested), await _workspace.ToldAsync(_mona, NoticeKind.AccessRequested)));
        InboxItemView asked = await AccessItemOfAsync(_lina);
        Assert.Equal(("Omar Haddad asks for access to the project Zeppelin", AccessRequestState.Open, true), (Plain(asked.Text), asked.AccessRequest!.State, asked.IsNew));
        Assert.True(Assert.Single(await Requests(_omar).GetHiddenItemsAsync(_launches, Ct)).IsRequested);
    }

    [Fact]
    public async Task A_request_for_an_item_of_a_team_with_no_lead_goes_to_the_nearest_lead_above()
    {
        long chairs = await _workspace.CreateTeamAsync("Chairs", _props);
        await _workspace.AddPersonToAsync("Rami Aziz", (chairs, TeamRole.Member));
        long hidden = await _sara.CreateProjectAsync("Stools", (chairs, ItemVisibility.Private));

        await Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = hidden }, Ct);

        Assert.Equal((1, 0), (await _workspace.ToldAsync(_sara, NoticeKind.AccessRequested), await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested)));
    }

    [Fact]
    public async Task A_repeat_request_is_refused_while_one_is_open_and_one_for_a_readable_item_is_not_needed()
    {
        await RequestZeppelinAsync(_omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestAlreadyOpen, () => RequestZeppelinAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessNotNeeded, () => RequestZeppelinAsync(_mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject,
            () => Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = _zeppelin + 1000 }, Ct));
        Assert.Equal(1, await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested));
    }

    [Fact]
    public async Task Two_requests_at_once_leave_one_open_and_tell_the_team_once()
    {
        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => RequestZeppelinAsync(_omar)), TestWorkspace.OutcomeAsync(() => RequestZeppelinAsync(_omar)));

        Assert.Equal([null, Refusal.AccessRequestAlreadyOpen], outcomes.OrderBy(outcome => outcome.HasValue));
        Assert.Equal(1, await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested));
    }

    [Fact]
    public async Task Granting_makes_the_requester_a_Project_member_tells_them_in_Activity_and_shows_who_answered_on_the_others_items()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_dina)).AccessRequest!.Id;

        await Requests(_lina).GrantAsync(requestId, Ct);

        Assert.Equal("Zeppelin", (await _workspace.Server.Api<IProjectService>(_omar.Browser).GetProjectAsync(new ProjectQuery { ProjectId = _zeppelin, IsHeaderOnly = true }, Ct)).Name);
        Assert.Equal(["Zeppelin", "Spring release"], (await Portfolios(_omar).GetPortfolioAsync(_launches, Ct)).Projects.Select(row => row.Name));
        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.AccessGranted, "Lina Haddad gave you access to the project Zeppelin", (long?)_zeppelin), (told.Kind, Plain(told.Text), told.ProjectId));
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.AddedToProject));
        InboxItemView others = await AccessItemOfAsync(_dina);
        Assert.Equal((AccessRequestState.Granted, "Lina Haddad", false), (others.AccessRequest!.State, others.AccessRequest.AnsweredBy!.Name, others.IsNew));
        Assert.Equal(0, (await Inbox(_dina).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.TeamIntake).NewCount);
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestClosed, () => Requests(_dina).DeclineAsync(new AccessDeclineForm { RequestId = requestId }, Ct));
    }

    [Fact]
    public async Task Declining_tells_the_requester_with_the_reason_naming_only_a_private_project_and_lets_them_ask_again()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id;

        await Requests(_dina).DeclineAsync(new AccessDeclineForm { RequestId = requestId, Reason = " Board only " }, Ct);

        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(("Dina Sabbagh declined your request for access to a private project of Art", "Board only", (long?)null),
            (Plain(told.Text), told.AccessRequest!.Reason, told.ProjectId));
        Assert.Equal(AccessRequestState.Declined, (await AccessItemOfAsync(_lina)).AccessRequest!.State);
        Assert.False(Assert.Single(await Requests(_omar).GetHiddenItemsAsync(_launches, Ct)).IsRequested);
        await RequestZeppelinAsync(_omar);
        Assert.Equal(2, await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested));
    }

    [Fact]
    public async Task Answering_at_once_lets_the_first_answer_win_and_refuses_the_other()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id;

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Requests(_lina).GrantAsync(requestId, Ct)),
            TestWorkspace.OutcomeAsync(() => Requests(_dina).DeclineAsync(new AccessDeclineForm { RequestId = requestId }, Ct)));

        Assert.Equal([null, Refusal.AccessRequestClosed], outcomes.OrderBy(outcome => outcome.HasValue));
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.AccessGranted) + await _workspace.ToldAsync(_omar, NoticeKind.AccessDeclined));
    }

    [Fact]
    public async Task Only_the_people_asked_to_answer_for_the_owning_team_may_answer()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAccessRequest, () => Requests(_mona).GrantAsync(requestId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAccessRequest, () => Requests(_sara).GrantAsync(requestId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAccessRequest, () => Requests(_omar).GrantAsync(requestId, Ct));
    }

    [Fact]
    public async Task An_open_request_closes_by_itself_once_the_item_is_readable_another_way_and_the_requester_is_not_told()
    {
        await RequestZeppelinAsync(_omar);

        await _workspace.Server.Api<IProjectService>(_mona.Browser).SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _zeppelin, Visibility = ItemVisibility.Public }, Ct);

        Assert.Equal(0, (await Inbox(_lina).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.TeamIntake).NewCount);
        InboxItemView asked = await AccessItemOfAsync(_dina);
        Assert.Equal((AccessRequestState.NoLongerNeeded, false), (asked.AccessRequest!.State, asked.IsNew));
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestClosed, () => Requests(_lina).GrantAsync(asked.AccessRequest.Id, Ct));
    }

    [Fact]
    public async Task An_open_request_for_a_deleted_project_leaves_Team_intake()
    {
        await RequestZeppelinAsync(_omar);

        await _workspace.Server.Api<IDeletionService>(_lina.Browser).DeleteProjectAsync(_zeppelin, Ct);

        Assert.DoesNotContain(await Inbox(_dina).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.AccessRequested);
        Assert.Equal(0, (await Inbox(_dina).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.TeamIntake).NewCount);
    }

    [Fact]
    public async Task Granting_a_request_for_a_Private_portfolio_makes_the_requester_a_Portfolio_member()
    {
        long board = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = (await Portfolios(_lina).GetPortfolioAsync(_launches, Ct)).TeamId, Visibility = ItemVisibility.Private }, Ct);
        await Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Portfolio, ItemId = board }, Ct);
        InboxItemView asked = await AccessItemOfAsync(_dina);
        Assert.Equal("Omar Haddad asks for access to the portfolio Board", Plain(asked.Text));

        await Requests(_dina).GrantAsync(asked.AccessRequest!.Id, Ct);

        Assert.Equal(["Omar Haddad"], (await Portfolios(_omar).GetPortfolioAsync(board, Ct)).Members.Select(member => member.Name));
        Assert.Equal((long?)board, Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct)).PortfolioId);
    }

    [Fact]
    public async Task Declining_reaches_the_portfolio_the_requester_watches()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id;
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, _launches), signal.SignalAsync);

        await Requests(_lina).DeclineAsync(new AccessDeclineForm { RequestId = requestId }, Ct);

        await signal.WaitAsync();
        Assert.False(Assert.Single(await Requests(_omar).GetHiddenItemsAsync(_launches, Ct)).IsRequested);
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private Task RequestZeppelinAsync(TestWorkspace.Member requester) =>
        Requests(requester).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = _zeppelin }, Ct);

    private async Task<InboxItemView> AccessItemOfAsync(TestWorkspace.Member recipient) =>
        Assert.Single(await Inbox(recipient).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.AccessRequested);

    private IAccessRequestService Requests(TestWorkspace.Member person) => _workspace.Server.Api<IAccessRequestService>(person.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member person) => _workspace.Server.Api<IPortfolioService>(person.Browser);

    private IInboxService Inbox(TestWorkspace.Member person) => _workspace.Server.Api<IInboxService>(person.Browser);
}
