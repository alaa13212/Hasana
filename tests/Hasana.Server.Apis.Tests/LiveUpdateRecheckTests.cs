using System.Net;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class LiveUpdateRecheckTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);

    /// <summary>The shortest time a connection of a session re-checked just now stays open.</summary>
    private static readonly TimeSpan SHORTEST_LIFE = TimeSpan.FromMinutes(25);

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        long other = await _workspace.CreateTeamAsync("Other");
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (other, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_connection_of_a_deactivated_person_ends_when_their_session_is_due_a_re_check_and_cannot_return()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(20));
        await using HubConnection connection = await StartWatchingAsync();
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(10));

        await _closed.Task.WaitAsync(TIMEOUT, Ct);
        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_connection_of_a_session_ended_by_a_reset_or_an_authenticator_code_closes_by_its_re_check_and_cannot_return(bool isReset)
    {
        await using HubConnection connection = await StartWatchingAsync();
        if (isReset)
            await _workspace.ResetPasswordAsync(_omar, new CookieContainer());
        else
            await new AccountBrowsers(_workspace, _omar).AddCodeAsync(_workspace.Server.CreateSessionBrowser(_omar.Id));

        _workspace.Server.Clock.Advance(RECHECK);

        await _closed.Task.WaitAsync(TIMEOUT, Ct);
        await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
    }

    [Fact]
    public async Task The_connection_of_a_person_who_signed_out_ends_and_cannot_return()
    {
        await using HubConnection connection = await StartWatchingAsync();
        await _workspace.Server.Api<ISignInService>(_omar.Browser).SignOutAsync(Ct);

        _workspace.Server.Clock.Advance(RECHECK);

        await _closed.Task.WaitAsync(TIMEOUT, Ct);
        await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
    }

    [Fact]
    public async Task A_request_of_an_open_connection_that_arrives_once_its_session_is_due_a_re_check_never_brings_the_session_back()
    {
        _workspace.Server.Clock.Advance(RECHECK);
        using HttpClient page = _workspace.Server.CreateOutsideClient(new CookieContainerHandler(_omar.Browser));

        using HttpResponseMessage answer = await page.GetAsync(new Uri($"{LiveUpdateMessages.PATH}?id=open", UriKind.Relative), Ct);

        Assert.Equal((HttpStatusCode.Unauthorized, false), (answer.StatusCode, answer.Headers.Contains("Set-Cookie")));
    }

    [Fact]
    public async Task A_connection_stays_open_until_shortly_before_the_re_check()
    {
        ChangeSignal signal = new();
        await using HubConnection connection = await StartWatchingAsync();
        connection.On<LiveItem>(LiveUpdateMessages.CHANGED, _ => signal.SignalAsync());

        _workspace.Server.Clock.Advance(SHORTEST_LIFE - TimeSpan.FromSeconds(1));
        await _mona.QuickAddAsync(_project, "Sketch the hero");

        await signal.WaitAsync();
        Assert.False(_closed.Task.IsCompleted);
    }

    [Fact]
    public async Task A_connection_opened_shortly_before_the_re_check_brings_it_forward()
    {
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);
        _workspace.Server.Clock.Advance(SHORTEST_LIFE);
        await using HubConnection connection = _workspace.Server.Connect(_omar.Browser);

        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Fact]
    public async Task A_page_open_past_its_re_checks_reads_again_and_keeps_hearing_of_changes()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        for (int recheck = 0; recheck < 3; recheck++)
        {
            _workspace.Server.Clock.Advance(RECHECK);
            await signal.WaitAsync();
            await signal.DrainAsync();

            await _mona.QuickAddAsync(_project, "Sketch the hero");
            await signal.WaitAsync();
            await signal.DrainAsync();
        }
    }

    [Fact]
    public async Task A_person_who_may_no_longer_read_a_project_stops_hearing_of_it_and_still_hears_of_the_rest()
    {
        ChangeSignal project = new();
        ChangeSignal list = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), project.SignalAsync);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, list.SignalAsync);
        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);
        await project.WaitAsync();
        await project.DrainAsync();
        await list.DrainAsync();

        _workspace.Server.Clock.Advance(RECHECK);
        await list.WaitAsync();
        await project.DrainAsync();
        await list.DrainAsync();
        await PublishAsync(new LiveItem(LiveItemKind.Project, _project));
        await PublishAsync(LiveItem.ProjectList);

        await list.WaitAsync();
        await project.AssertNoneAsync();
    }

    [Fact]
    public async Task A_provider_session_kept_only_by_its_open_page_trades_its_refresh_token_once_at_each_re_check_and_goes_on()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        CookieContainer sara = await SignInSaraAsync(server);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await server.ChangeFeed(sara).WatchAsync(LiveItem.ProjectList, signal.SignalAsync);

        for (int recheck = 1; recheck <= 3; recheck++)
        {
            server.Clock.Advance(RECHECK);
            await signal.WaitAsync();
            await signal.DrainAsync();
            Assert.Equal(recheck, server.Provider.RefreshCount);
        }

        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
    }

    [Theory]
    [InlineData(10, 16)]
    [InlineData(24, 2)]
    [InlineData(26, 0)]
    public async Task An_answer_that_arrives_after_an_early_re_check_never_brings_the_traded_refresh_token_back(int askedAt, int minutesUntilReconnect)
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        CookieContainer sara = await SignInSaraAsync(server);
        using IServiceScope page = TestApiClientFactory.CreateScope(server.CreateOutsideClient(new FailureDetailHandler(), new CookieContainerHandler(sara)));
        server.Clock.Advance(TimeSpan.FromMinutes(askedAt));
        ReconnectDuringNextCall(server, new Reconnection(sara, TimeSpan.FromMinutes(minutesUntilReconnect)));

        await HasanaServer.StartProviderSignInAsync(page.ServiceProvider.GetRequiredService<ISignInService>());

        Assert.Null(server.Provider.WhileConfigurationIsRead);
        server.Clock.Advance(RECHECK);
        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
        Assert.Equal(2, server.Provider.RefreshCount);
    }

    [Fact]
    public async Task Calls_shortly_before_the_re_check_leave_the_cookie_as_it_is_and_earlier_ones_renew_it()
    {
        ISignInService signIn = _workspace.Server.Api<ISignInService>(_omar.Browser);
        string first = SessionCookieOf(_omar.Browser);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(20));
        await signIn.GetStateAsync(Ct);
        string renewed = SessionCookieOf(_omar.Browser);

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await signIn.GetStateAsync(Ct);

        Assert.NotEqual(first, renewed);
        Assert.Equal(renewed, SessionCookieOf(_omar.Browser));
    }

    [Fact]
    public async Task A_page_left_open_does_not_keep_its_session_past_30_days_without_use()
    {
        ISignInService signIn = _workspace.Server.Api<ISignInService>(_omar.Browser);
        for (int week = 0; week < 4; week++)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
            await using HubConnection returned = _workspace.Server.Connect(_omar.Browser);
            await returned.StartAsync(Ct);
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(30));
            Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        }

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(2));

        await using HubConnection late = _workspace.Server.Connect(_omar.Browser);
        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => late.StartAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Using_a_page_after_a_live_re_check_lets_its_session_last_30_more_days()
    {
        ISignInService signIn = _workspace.Server.Api<ISignInService>(_omar.Browser);
        ChangeSignal signal = new();
        await using (await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.ProjectList, signal.SignalAsync))
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromDays(20));
            await signal.WaitAsync();
        }

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await signIn.GetStateAsync(Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(29));

        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_page_whose_session_ended_is_told_so_once_when_its_connection_returns()
    {
        ChangeSignal ended = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser, () => ended.SignalAsync()).WatchAsync(LiveItem.ProjectList, () => Task.CompletedTask);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        _workspace.Server.Clock.Advance(RECHECK);

        await ended.WaitAsync();
        _workspace.Server.Clock.Advance(RECHECK);
        await ended.AssertNoneAsync();
    }

    [Fact]
    public async Task A_page_that_cannot_reach_the_hub_keeps_trying_and_hears_of_changes_once_it_can()
    {
        ChangeSignal signal = new();
        BreakableNetwork network = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeedThrough(_omar.Browser, network).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        network.IsBroken = true;

        _workspace.Server.Clock.Advance(RECHECK);
        for (int failure = 1; failure <= 8; failure++)
        {
            await network.WaitForFailureAsync();
            await WaitForLoggedFailuresAsync(network.Log, failure);
            if (failure == 8)
                network.IsBroken = false;

            await signal.AssertNoneAsync();
            _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await signal.WaitAsync();
        await signal.DrainAsync();
        await _mona.QuickAddAsync(_project, "Sketch the hero");
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_page_that_no_longer_watches_anything_stops_trying_to_reach_the_hub()
    {
        BreakableNetwork network = new();
        IAsyncDisposable watch = await _workspace.Server.ChangeFeedThrough(_omar.Browser, network).WatchAsync(LiveItem.ProjectList, () => Task.CompletedTask);
        network.IsBroken = true;
        _workspace.Server.Clock.Advance(RECHECK);
        await network.WaitForFailureAsync();
        await WaitForLoggedFailuresAsync(network.Log, 1);

        await watch.DisposeAsync();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await network.AssertNoFailureAsync();
    }

    private static async Task WaitForLoggedFailuresAsync(ListLogger<ChangeFeed> log, int count)
    {
        while (log.Messages.Count(message => message.Contains("attempt", StringComparison.Ordinal)) < count)
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
    }

    private static string SessionCookieOf(CookieContainer browser) => browser.GetAllCookies().Single(cookie => cookie.Name == "hasana.session").Value;

    /// <summary>Connects the provider and signs Sara in through it in a new browser; that browser.</summary>
    private static async Task<CookieContainer> SignInSaraAsync(HasanaSession server)
    {
        await SignInProviderTests.ConnectAsync(server, await SignInProviderTests.SetUpAsync(server));
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, new ProviderAccount("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani"));
        return sara;
    }

    /// <summary>A started connection of Omar's browser that watches the project and completes <see cref="_closed" /> once it closes.</summary>
    private async Task<HubConnection> StartWatchingAsync()
    {
        HubConnection connection = _workspace.Server.Connect(_omar.Browser);
        connection.Closed += CloseAsync;
        await connection.StartAsync(Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Project, _project), Ct);
        return connection;
    }

    private Task CloseAsync(Exception? exception)
    {
        _closed.TrySetResult();
        return Task.CompletedTask;
    }

    private Task PublishAsync(LiveItem item) =>
        _workspace.Server.Services.GetRequiredService<IChangePublisher>().PublishAsync([item], Ct);

    /// <summary>Makes the browser reconnect during its next call that reads the provider's configuration.</summary>
    private static void ReconnectDuringNextCall(HasanaSession server, Reconnection reconnection) => server.Provider.WhileConfigurationIsRead = async () =>
    {
        server.Provider.WhileConfigurationIsRead = null;
        server.Clock.Advance(reconnection.Wait);
        await using HubConnection connection = server.Connect(reconnection.Browser);
        await connection.StartAsync(Ct);
        Assert.Equal(1, server.Provider.RefreshCount);
    };

    /// <summary>A live-update connection that <paramref name="Browser" /> opens <paramref name="Wait" /> after a call began.</summary>
    private readonly record struct Reconnection(CookieContainer Browser, TimeSpan Wait);
}
