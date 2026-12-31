using Hasana.Application.AccessRequests;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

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
    private long _art;
    private long _props;
    private long _zeppelin;
    private long _launches;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        long art = _art = await _workspace.CreateTeamAsync("Art", studio);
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
    public async Task The_banner_names_an_unreadable_nested_portfolio_beside_a_project_and_lets_its_reader_ask_for_it()
    {
        long board = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await Portfolios(_lina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedPortfolioIds = [board] }, Ct);

        await Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Portfolio, ItemId = board }, Ct);

        Assert.Equal([new HiddenItemRow(AccessItem.OfProject(_zeppelin), "Art", IsRequested: false), new HiddenItemRow(AccessItem.OfPortfolio(board), "Art", IsRequested: true)],
            await Requests(_omar).GetHiddenItemsAsync(_launches, Ct));
        Assert.Equal(2, (await Portfolios(_omar).GetPortfolioAsync(_launches, Ct)).HiddenItemCount);
        Assert.Equal("Omar Haddad asks for access to the portfolio Board", Plain((await AccessItemOfAsync(_lina)).Text));
        Assert.Empty(await Requests(_mona).GetHiddenItemsAsync(_launches, Ct));
    }

    [Fact]
    public async Task A_deleted_project_leaves_the_banner_and_the_count_and_a_restored_one_returns_to_both()
    {
        await _workspace.Server.Api<IDeletionService>(_lina.Browser).DeleteProjectAsync(_zeppelin, Ct);

        Assert.Equal((0, 0), await HiddenFromAsync(_omar));
        Assert.Equal((0, 0), await HiddenFromAsync(_mona));

        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = _zeppelin }, Ct);

        Assert.Equal((1, 1), await HiddenFromAsync(_omar));
        Assert.Equal((0, 0), await HiddenFromAsync(_mona));
        Assert.Equal(["Zeppelin", "Spring release"], (await Portfolios(_mona).GetPortfolioAsync(_launches, Ct)).Projects.Select(row => row.Name));
    }

    [Fact]
    public async Task A_request_for_an_item_of_a_team_with_no_lead_goes_to_the_nearest_lead_above()
    {
        long chairs = await _workspace.CreateTeamAsync("Chairs", _props);
        await _workspace.AddPersonToAsync("Rami Aziz", (chairs, TeamRole.Member));
        long hidden = await _sara.CreateProjectAsync("Stools", (chairs, ItemVisibility.Private));
        await Portfolios(_sara).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [hidden] }, Ct);

        await Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = hidden }, Ct);

        Assert.Equal((1, 0), (await _workspace.ToldAsync(_sara, NoticeKind.AccessRequested), await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested)));
    }

    [Fact]
    public async Task A_repeat_request_is_refused_while_one_is_open_and_one_for_a_readable_item_is_not_needed()
    {
        await RequestZeppelinAsync(_omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestAlreadyOpen, () => RequestZeppelinAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessNotNeeded, () => RequestZeppelinAsync(_mona));
        Assert.Equal(1, await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested));
    }

    [Fact]
    public async Task A_request_for_an_item_no_readable_portfolio_lists_is_refused_exactly_as_one_for_an_item_that_does_not_exist()
    {
        long unlisted = await _mona.CreateProjectAsync("Vault", (_art, ItemVisibility.Private));
        long board = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);

        string?[] projects = await Task.WhenAll(RefusalTextAsync(AccessItemKind.Project, unlisted), RefusalTextAsync(AccessItemKind.Project, unlisted + 1000));
        string?[] portfolios = await Task.WhenAll(RefusalTextAsync(AccessItemKind.Portfolio, board), RefusalTextAsync(AccessItemKind.Portfolio, board + 1000));

        Assert.Equal(projects[1], projects[0]);
        Assert.Equal(portfolios[1], portfolios[0]);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = unlisted }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Portfolio, ItemId = board }, Ct));
        Assert.Equal(0, await _workspace.ToldAsync(_lina, NoticeKind.AccessRequested));
    }

    [Fact]
    public async Task An_agent_token_opens_no_web_API_to_ask_for_or_answer_Access_requests()
    {
        await RequestZeppelinAsync(_omar);
        long requestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id;
        AgentClientCalls.Connected agent = await _workspace.Server.Agents.ConnectAsync(_lina.Browser);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        HttpStatusCode[] answers =
        [
            (await bearer.PostAsJsonAsync("/api/app/AccessRequestService/Request", new { Kind = AccessItemKind.Project, ItemId = _zeppelin }, Ct)).StatusCode,
            (await bearer.PostAsJsonAsync("/api/app/AccessRequestService/Grant", requestId, Ct)).StatusCode,
            (await bearer.PostAsJsonAsync("/api/app/AccessRequestService/Decline", new { RequestId = requestId }, Ct)).StatusCode,
        ];

        Assert.All(answers, status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        Assert.Equal(AccessRequestState.Open, (await AccessItemOfAsync(_lina)).AccessRequest!.State);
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
        Assert.Equal(1, await TeamIntakeNewCountAsync(_lina));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _lina.Id), signal.SignalAsync);

        await _workspace.Server.Api<IProjectService>(_mona.Browser).SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _zeppelin, Visibility = ItemVisibility.Public }, Ct);

        await signal.WaitAsync();
        Assert.Equal(0, await TeamIntakeNewCountAsync(_lina));
        InboxItemView asked = await AccessItemOfAsync(_dina);
        Assert.Equal((AccessRequestState.NoLongerNeeded, false), (asked.AccessRequest!.State, asked.IsNew));
        Assert.Empty(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AccessRequestClosed, () => Requests(_lina).GrantAsync(asked.AccessRequest.Id, Ct));
    }

    [Fact]
    public async Task An_open_request_closes_the_moment_the_requester_joins_the_owning_team_even_if_they_leave_before_anyone_reads_it()
    {
        await RequestZeppelinAsync(_omar);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_dina.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _dina.Id), signal.SignalAsync);

        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);

        await signal.WaitAsync();
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _omar.Id, Ct);
        Assert.Equal(0, await TeamIntakeNewCountAsync(_dina));
        await RequestZeppelinAsync(_omar);
        Assert.Equal(1, await TeamIntakeNewCountAsync(_dina));
    }

    [Fact]
    public async Task An_open_request_closes_the_moment_the_requester_is_made_a_Project_member()
    {
        await RequestZeppelinAsync(_omar);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _lina.Id), signal.SignalAsync);

        await _workspace.Server.Api<IProjectService>(_mona.Browser).AddMemberAsync(new ProjectMemberForm { ProjectId = _zeppelin, PersonId = _omar.Id }, Ct);

        await signal.WaitAsync();
        Assert.Equal(0, await TeamIntakeNewCountAsync(_lina));
        Assert.Equal(AccessRequestState.NoLongerNeeded, (await AccessItemOfAsync(_lina)).AccessRequest!.State);
    }

    [Fact]
    public async Task An_open_request_for_a_deleted_project_leaves_Team_intake()
    {
        await RequestZeppelinAsync(_omar);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_dina.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _dina.Id), signal.SignalAsync);

        await _workspace.Server.Api<IDeletionService>(_lina.Browser).DeleteProjectAsync(_zeppelin, Ct);

        await signal.WaitAsync();
        Assert.Equal(0, await TeamIntakeNewCountAsync(_dina));
        Assert.DoesNotContain(await Inbox(_dina).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.AccessRequested);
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

    [Fact]
    public async Task Requesting_and_answering_access_to_a_nested_portfolio_reaches_the_portfolio_the_requester_watches()
    {
        long board = await NestBoardAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, _launches), signal.SignalAsync);

        await RequestPortfolioAsync(board);

        await signal.WaitAsync();
        Assert.True(await IsRequestedAsync(board));
        await signal.DrainAsync();

        await Requests(_lina).DeclineAsync(new AccessDeclineForm { RequestId = (await AccessItemOfAsync(_lina)).AccessRequest!.Id }, Ct);

        await signal.WaitAsync();
        Assert.False(await IsRequestedAsync(board));
    }

    [Fact]
    public async Task Granting_access_to_a_portfolio_makes_the_requester_a_Portfolio_member_who_reads_it_and_tells_them_in_Activity()
    {
        long board = await NestBoardAsync();
        await RequestPortfolioAsync(board);

        await Requests(_lina).GrantAsync((await AccessItemOfAsync(_lina)).AccessRequest!.Id, Ct);

        PortfolioDetail read = await Portfolios(_omar).GetPortfolioAsync(board, Ct);
        Assert.Equal(("Board only", "Omar Haddad", false), (read.Name, Assert.Single(read.Members).Name, read.CanEdit));
        Assert.Equal([board], (await Portfolios(_omar).GetPortfolioAsync(_launches, Ct)).Portfolios.Select(row => row.PortfolioId));
        InboxItemView told = Assert.Single(await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.AccessGranted, "Lina Haddad gave you access to the portfolio Board only"), (told.Kind, Plain(told.Text)));
        InboxItemView others = await AccessItemOfAsync(_dina);
        Assert.Equal((AccessRequestState.Granted, "Lina Haddad", false), (others.AccessRequest!.State, others.AccessRequest.AnsweredBy!.Name, others.IsNew));
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private async Task<int> TeamIntakeNewCountAsync(TestWorkspace.Member recipient) =>
        (await Inbox(recipient).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.TeamIntake).NewCount;

    /// <summary>The whole answer refusing Omar's request for an item, as the web API sends it.</summary>
    private async Task<string?> RefusalTextAsync(AccessItemKind kind, long itemId)
    {
        HttpClient browser = _workspace.Server.CreateDefaultClient(new CookieContainerHandler(_omar.Browser));
        HttpResponseMessage answer = await browser.PostAsJsonAsync("/api/app/AccessRequestService/Request", new AccessRequestForm { Kind = kind, ItemId = itemId }, Ct);
        return $"{(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync(Ct)}";
    }

    /// <summary>Nests Board only, a Private portfolio of Art, in Launches and answers its id.</summary>
    private async Task<long> NestBoardAsync()
    {
        long board = await Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board only", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await Portfolios(_lina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedPortfolioIds = [board] }, Ct);
        return board;
    }

    private Task RequestPortfolioAsync(long portfolioId) =>
        Requests(_omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Portfolio, ItemId = portfolioId }, Ct);

    private async Task<bool> IsRequestedAsync(long portfolioId) =>
        (await Requests(_omar).GetHiddenItemsAsync(_launches, Ct)).Single(item => item.Item == new AccessItem(AccessItemKind.Portfolio, portfolioId)).IsRequested;

    private Task RequestZeppelinAsync(TestWorkspace.Member requester) =>
        Requests(requester).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = _zeppelin }, Ct);

    private async Task<InboxItemView> AccessItemOfAsync(TestWorkspace.Member recipient) =>
        Assert.Single(await Inbox(recipient).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.AccessRequested);

    /// <summary>How many items the banner of Launches shows a person, and how many the portfolio counts as hidden from them.</summary>
    private async Task<(int Shown, int Counted)> HiddenFromAsync(TestWorkspace.Member person) =>
        ((await Requests(person).GetHiddenItemsAsync(_launches, Ct)).Count, (await Portfolios(person).GetPortfolioAsync(_launches, Ct)).HiddenItemCount);

    private IAccessRequestService Requests(TestWorkspace.Member person) => _workspace.Server.Api<IAccessRequestService>(person.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member person) => _workspace.Server.Api<IPortfolioService>(person.Browser);

    private IInboxService Inbox(TestWorkspace.Member person) => _workspace.Server.Api<IInboxService>(person.Browser);
}
