using System.Net;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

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
        await SignInProviderTests.ConnectAsync(server, await SignInProviderTests.SetUpAsync(server));
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, new ProviderAccount("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani"));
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
}
