using System.Net;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a person arranges the Widgets of their Home page.</summary>
public sealed class HomePageTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;
    private long _print;
    private long _sales;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _print = await _workspace.CreateTeamAsync("Print");
        _sales = await _workspace.CreateTeamAsync("Sales");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Home_page_never_changed_starts_with_every_Widget_but_Recent_activity()
    {
        WidgetArrangement home = await Home(_mona).GetArrangementAsync(Ct);

        Assert.False(home.IsChanged);
        Assert.Equal(
            [
                new WidgetPlace(WidgetKind.TodayStrip, true), new WidgetPlace(WidgetKind.MyNumbers, true), new WidgetPlace(WidgetKind.UpNext), new WidgetPlace(WidgetKind.WaitingOnOthers),
                new WidgetPlace(WidgetKind.UpcomingDeadlines), new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.Projects, true), new WidgetPlace(WidgetKind.TeamNumbers, true),
                new WidgetPlace(WidgetKind.ActivityGrid, true), new WidgetPlace(WidgetKind.PrivateNotes),
            ],
            home.Places);
        Assert.Equal([WidgetKind.RecentActivity], home.MissingKinds());
    }

    [Fact]
    public async Task Widgets_are_moved_sized_removed_and_added_on_every_device_of_the_person_and_nobody_elses()
    {
        await RemoveOtherWidgetsAsync();
        await MoveAsync(WidgetKind.Drafts, WidgetKind.TodayStrip);
        await MoveAsync(WidgetKind.TodayStrip, null);
        await Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.UpNext, IsFullWidth = true }, Ct);
        await RemoveAsync(WidgetKind.WaitingOnOthers);

        WidgetArrangement arranged = await _workspace.Server.Api<IHomePageService>(_workspace.Server.CreateSessionBrowser(_mona.Id)).GetArrangementAsync(Ct);
        Assert.True(arranged.IsChanged);
        Assert.Equal([new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.UpNext, true), new WidgetPlace(WidgetKind.TodayStrip, true)], arranged.Places);
        Assert.False((await Home(_sara).GetArrangementAsync(Ct)).IsChanged);

        await RemoveAsync(WidgetKind.UpNext);
        await AddAsync(WidgetKind.UpNext);
        await AddAsync(WidgetKind.UpNext);

        Assert.Equal([new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.TodayStrip, true), new WidgetPlace(WidgetKind.UpNext)], (await Home(_mona).GetArrangementAsync(Ct)).Places);
    }

    [Fact]
    public async Task A_Widget_that_is_unknown_or_was_removed_in_another_tab_is_refused()
    {
        await RemoveAsync(WidgetKind.Drafts);

        await TestWorkspace.AssertRefusedAsync(Refusal.WidgetNotOnHomePage, () => MoveAsync(WidgetKind.Drafts, null));
        await TestWorkspace.AssertRefusedAsync(Refusal.WidgetNotOnHomePage, () => Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.Drafts }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WidgetNotOnHomePage, () => RemoveAsync(WidgetKind.Drafts));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => AddAsync((WidgetKind)999));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).UndoResetAsync(new UndoHomePageResetForm { Earlier = new WidgetArrangement([new WidgetPlace((WidgetKind)999)], true) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).UndoResetAsync(new UndoHomePageResetForm { Earlier = new WidgetArrangement([new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.Drafts, true)], true) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).PutWidgetBackAsync(new PutWidgetBackForm { Kind = WidgetKind.Drafts, Earlier = new WidgetArrangement([], true) }, Ct));
    }

    [Fact]
    public async Task Undoing_a_removal_puts_the_Widget_back_in_its_place_at_its_width_and_keeps_what_was_changed_meanwhile()
    {
        await RemoveOtherWidgetsAsync();
        await Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.UpNext, IsFullWidth = true }, Ct);
        WidgetArrangement earlier = await RemoveAsync(WidgetKind.UpNext);
        await MoveAsync(WidgetKind.Drafts, WidgetKind.TodayStrip);
        await RemoveAsync(WidgetKind.TodayStrip);

        await PutBackAsync(WidgetKind.UpNext, earlier);
        await PutBackAsync(WidgetKind.UpNext, earlier);

        Assert.Equal([new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.UpNext, true), new WidgetPlace(WidgetKind.WaitingOnOthers)], (await Home(_mona).GetArrangementAsync(Ct)).Places);
    }

    [Fact]
    public async Task Undoing_the_only_change_ever_made_leaves_a_Home_page_that_was_never_changed()
    {
        await PutBackAsync(WidgetKind.UpNext, await RemoveAsync(WidgetKind.UpNext));

        Assert.False((await Home(_mona).GetArrangementAsync(Ct)).IsChanged);
    }

    [Fact]
    public async Task Reset_returns_the_start_and_its_undo_brings_back_the_whole_arrangement()
    {
        await RemoveOtherWidgetsAsync();
        await Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.Drafts, IsFullWidth = true }, Ct);
        await RemoveAsync(WidgetKind.TodayStrip);

        WidgetArrangement earlier = await Home(_mona).ResetAsync(Ct);
        WidgetArrangement reset = await Home(_mona).GetArrangementAsync(Ct);
        await Home(_mona).UndoResetAsync(new UndoHomePageResetForm { Earlier = earlier }, Ct);
        WidgetArrangement undone = await Home(_mona).GetArrangementAsync(Ct);

        Assert.Equal(WidgetArrangement.START.Places, reset.Places);
        Assert.False(reset.IsChanged);
        Assert.Equal([new WidgetPlace(WidgetKind.UpNext), new WidgetPlace(WidgetKind.WaitingOnOthers), new WidgetPlace(WidgetKind.Drafts, true)], undone.Places);
    }

    [Fact]
    public async Task A_reset_is_not_undone_over_what_another_tab_changed_after_it()
    {
        await RemoveAsync(WidgetKind.TodayStrip);
        WidgetArrangement earlier = await Home(_mona).ResetAsync(Ct);
        await RemoveAsync(WidgetKind.Drafts);

        await TestWorkspace.AssertRefusedAsync(Refusal.HomePageChangedSince, () => Home(_mona).UndoResetAsync(new UndoHomePageResetForm { Earlier = earlier }, Ct));

        Assert.Equal([WidgetKind.TodayStrip, WidgetKind.MyNumbers, WidgetKind.UpNext, WidgetKind.WaitingOnOthers, WidgetKind.UpcomingDeadlines, WidgetKind.Projects, WidgetKind.TeamNumbers, WidgetKind.ActivityGrid, WidgetKind.PrivateNotes], (await Home(_mona).GetArrangementAsync(Ct)).Places.Select(place => place.Kind));
    }

    [Fact]
    public async Task Changes_two_tabs_make_at_once_all_land()
    {
        await RemoveOtherWidgetsAsync();
        await Task.WhenAll(
            MoveAsync(WidgetKind.Drafts, WidgetKind.TodayStrip),
            RemoveAsync(WidgetKind.WaitingOnOthers),
            Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.UpNext, IsFullWidth = true }, Ct));

        Assert.Equal([new WidgetPlace(WidgetKind.Drafts), new WidgetPlace(WidgetKind.TodayStrip, true), new WidgetPlace(WidgetKind.UpNext, true)], (await Home(_mona).GetArrangementAsync(Ct)).Places);
    }

    [Fact]
    public async Task A_Widget_about_teams_keeps_the_teams_ticked_until_none_is_or_it_is_added_afresh()
    {
        await MoveAsync(WidgetKind.TeamNumbers, WidgetKind.TodayStrip);
        await TickAsync(_mona, _print);
        await TickAsync(_mona, _art, _print);
        await Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.TeamNumbers }, Ct);
        await MoveAsync(WidgetKind.TeamNumbers, null);
        Assert.Equal([_print, _art], await ChosenAsync(_mona));
        Assert.Null(await ChosenAsync(_sara));

        await UntickAsync(_print);
        Assert.Equal([_art], await ChosenAsync(_mona));
        await UntickAsync(_art);
        Assert.Null(await ChosenAsync(_mona));

        await TickAsync(_mona, _art);
        await Home(_mona).FollowOwnTeamsAsync(new WidgetForm { Kind = WidgetKind.TeamNumbers }, Ct);
        Assert.Null(await ChosenAsync(_mona));

        await TickAsync(_mona, _print);
        WidgetArrangement earlier = await RemoveAsync(WidgetKind.TeamNumbers);
        await AddAsync(WidgetKind.TeamNumbers);
        Assert.Null(await ChosenAsync(_mona));
        await RemoveAsync(WidgetKind.TeamNumbers);
        await PutBackAsync(WidgetKind.TeamNumbers, earlier);
        Assert.Equal([_print], await ChosenAsync(_mona));

        await Home(_mona).UndoResetAsync(new UndoHomePageResetForm { Earlier = await Home(_mona).ResetAsync(Ct) }, Ct);
        Assert.Equal([_print], await ChosenAsync(_mona));
    }

    [Fact]
    public async Task Someone_in_no_team_picks_teams_too()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Salem");

        await TickAsync(omar, _art, _print);
        await TickAsync(omar, _sales);

        Assert.Equal([_art, _print, _sales], await ChosenAsync(omar));
    }

    [Fact]
    public async Task Teams_ticked_and_unticked_in_two_tabs_at_once_all_land()
    {
        await TickAsync(_mona, _art);

        await Task.WhenAll(TickAsync(_mona, _print), UntickAsync(_art), TickAsync(_mona, _sales));

        Assert.Equal(new[] { _print, _sales }.Order(), (await ChosenAsync(_mona))!.Order());
    }

    [Fact]
    public async Task First_picks_someone_in_no_team_makes_in_two_tabs_at_once_all_land()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Salem");

        await Task.WhenAll(TickAsync(omar, _art, _print), TickAsync(omar, _sales));

        Assert.Equal(new[] { _art, _print, _sales }.Order(), (await ChosenAsync(omar))!.Order());
    }

    [Fact]
    public async Task Teams_are_chosen_only_for_a_Widget_about_teams_that_is_there_and_only_teams_there_are()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).TickTeamsAsync(new WidgetTeamsForm { Kind = WidgetKind.MyNumbers, TeamIds = [_art] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).TickTeamsAsync(new WidgetTeamsForm { Kind = (WidgetKind)999, TeamIds = [_art] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).UntickTeamAsync(new WidgetTeamForm { Kind = WidgetKind.MyNumbers, TeamId = _art }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWidget, () => Home(_mona).FollowOwnTeamsAsync(new WidgetForm { Kind = WidgetKind.MyNumbers }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => TickAsync(_mona, _art, TestWorkspace.UNKNOWN_ID));
        await RemoveAsync(WidgetKind.TeamNumbers);
        await TestWorkspace.AssertRefusedAsync(Refusal.WidgetNotOnHomePage, () => TickAsync(_mona, _art));
        await TestWorkspace.AssertRefusedAsync(Refusal.WidgetNotOnHomePage, () => UntickAsync(_art));
    }

    [Fact]
    public async Task Live_updates_tell_only_the_person_that_their_Home_page_changed()
    {
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.HomePage, _mona.Id), signal.SignalAsync);
        ChangeSignal other = new();
        await using IAsyncDisposable refused = await feed.WatchAsync(new LiveItem(LiveItemKind.HomePage, _sara.Id), other.SignalAsync);

        await MoveAsync(WidgetKind.Drafts, WidgetKind.TodayStrip);
        await signal.WaitAsync();
        await Home(_mona).SizeWidgetAsync(new SizeWidgetForm { Kind = WidgetKind.Drafts, IsFullWidth = true }, Ct);
        await signal.WaitAsync();
        await Home(_mona).ResetAsync(Ct);
        await signal.WaitAsync();
        await Home(_sara).RemoveWidgetAsync(new WidgetForm { Kind = WidgetKind.Drafts }, Ct);

        await other.AssertNoneAsync();
    }

    [Fact]
    public async Task An_agent_has_no_tool_that_reads_the_Home_page_and_its_token_opens_no_web_API_to_it()
    {
        AgentClientCalls.Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", connected.AccessToken);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);

        Assert.DoesNotContain(tools, tool => (tool.Name + tool.Description).Contains("widget", StringComparison.OrdinalIgnoreCase) || tool.Description.Contains("home page", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync("/api/app/HomePageService/GetArrangement", new { }, Ct)).StatusCode);
    }

    private IHomePageService Home(TestWorkspace.Member member) => _workspace.Server.Api<IHomePageService>(member.Browser);

    private Task TickAsync(TestWorkspace.Member member, params long[] teamIds) =>
        Home(member).TickTeamsAsync(new WidgetTeamsForm { Kind = WidgetKind.TeamNumbers, TeamIds = [.. teamIds] }, Ct);

    private Task UntickAsync(long teamId) => Home(_mona).UntickTeamAsync(new WidgetTeamForm { Kind = WidgetKind.TeamNumbers, TeamId = teamId }, Ct);

    private async Task<IReadOnlyList<long>?> ChosenAsync(TestWorkspace.Member member) =>
        (await Home(member).GetArrangementAsync(Ct)).Places.Single(place => place.Kind == WidgetKind.TeamNumbers).TeamIds;

    /// <summary>Leaves the Today strip, Up next, Waiting on others and Drafts on Mona's Home page.</summary>
    private async Task RemoveOtherWidgetsAsync()
    {
        foreach (WidgetKind kind in new[] { WidgetKind.PrivateNotes, WidgetKind.MyNumbers, WidgetKind.TeamNumbers, WidgetKind.ActivityGrid, WidgetKind.UpcomingDeadlines, WidgetKind.Projects })
            await RemoveAsync(kind);
    }

    private Task MoveAsync(WidgetKind kind, WidgetKind? before) => Home(_mona).MoveWidgetAsync(new MoveWidgetForm { Kind = kind, Before = before }, Ct);

    private Task AddAsync(WidgetKind kind) => Home(_mona).AddWidgetAsync(new WidgetForm { Kind = kind }, Ct);

    private Task<WidgetArrangement> RemoveAsync(WidgetKind kind) => Home(_mona).RemoveWidgetAsync(new WidgetForm { Kind = kind }, Ct);

    private Task PutBackAsync(WidgetKind kind, WidgetArrangement earlier) => Home(_mona).PutWidgetBackAsync(new PutWidgetBackForm { Kind = kind, Earlier = earlier }, Ct);
}
