using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateLimitTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int LISTS_TO_THE_LIMIT = LiveUpdateMessages.MAX_WATCHED / LiveUpdateMessages.MAX_ITEMS;
    private const int LISTS_BEYOND = 4;
    private const int CALLS_AT_ONCE = 8;

    public static TheoryData<LiveItemKind> KindsOfOneItem => [LiveItemKind.ProjectList, LiveItemKind.PortfolioList, LiveItemKind.GoalList, LiveItemKind.Import, LiveItemKind.ImportMapping];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly HubTrouble _hub = new() { IsEveryItemReadable = true };
    private TestWorkspace _workspace = null!;

    public async ValueTask InitializeAsync() => _workspace = await TestWorkspace.StartAloneAsync(postgres, Configure);

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [MemberData(nameof(KindsOfOneItem))]
    public async Task A_kind_with_one_item_is_watched_by_the_id_of_that_item_only(LiveItemKind kind)
    {
        await using HubConnection connection = await ConnectAsync();

        foreach (long id in new[] { 1, -1, long.MaxValue })
        {
            await AssertRefusedAsync(connection, new LiveItem(kind, id));
            await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<bool>(LiveUpdateMessages.WATCH_READ, new LiveItem(kind, id), TimeSpan.Zero, Ct));
        }

        Assert.Empty(_hub.Joined);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(kind, 0), Ct);
        Assert.Single(_hub.Joined);
    }

    [Fact]
    public async Task A_full_connection_refuses_new_items_keeps_those_it_has_and_takes_new_ones_once_it_leaves_some()
    {
        await using HubConnection connection = await ConnectAsync();
        foreach (int number in Enumerable.Range(0, LISTS_TO_THE_LIMIT))
            Assert.Empty(await RefusedAsync(connection, ListOf(number)));

        Assert.Equal(LiveUpdateMessages.MAX_WATCHED, _hub.Joined.Count);
        LiveItem[] beyond = ListOf(LISTS_TO_THE_LIMIT);
        await AssertRefusedAsync(connection, beyond[0]);
        await AssertRefusedAsync(connection, LiveItem.ProjectList);
        Assert.Equal(beyond, await RefusedAsync(connection, beyond));
        Assert.Empty(await RefusedAsync(connection, ListOf(0)));
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, ListOf(0)[0], Ct);

        await connection.InvokeAsync(LiveUpdateMessages.UNWATCH, ListOf(0)[0], Ct);
        await connection.InvokeAsync(LiveUpdateMessages.UNWATCH, ListOf(0)[0], Ct);
        await connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, ListOf(0)[..3], Ct);
        await connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, beyond, Ct);

        Assert.Equal(beyond[3..], await RefusedAsync(connection, beyond));
        Assert.Equal(LiveUpdateMessages.MAX_WATCHED, _hub.Joined.Count);
    }

    [Fact]
    public async Task Calls_made_at_once_take_no_more_than_the_limit_and_leave_nothing_counted_behind()
    {
        await using HubConnection connection = await ConnectAsync();
        LiveItem[][] lists = Enumerable.Range(0, LISTS_TO_THE_LIMIT + LISTS_BEYOND).Select(ListOf).ToArray();

        IReadOnlyList<LiveItem>[] refused = await Task.WhenAll(lists.Concat(lists).Select(list => RefusedAsync(connection, list)));

        Assert.Equal(LiveUpdateMessages.MAX_WATCHED, _hub.Joined.Count);
        Assert.Equal(LISTS_BEYOND * LiveUpdateMessages.MAX_ITEMS, refused.SelectMany(items => items).Distinct().Count());

        await Task.WhenAll(lists.Select(list => connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, list, Ct)));
        Assert.Empty(_hub.Joined);
        foreach (LiveItem[] list in lists.Take(LISTS_TO_THE_LIMIT))
            Assert.Empty(await RefusedAsync(connection, list));
    }

    [Fact]
    public async Task A_browser_beyond_the_limit_keeps_its_connection_and_does_not_ask_again_for_what_was_refused()
    {
        IChangeFeed feed = _workspace.Server.ChangeFeed(_workspace.Admin.Browser);
        ChangeSignal signal = new();
        int opened = _hub.Opened;
        LiveItem drafts = new(LiveItemKind.Drafts, _workspace.Admin.Id);
        LiveItem[] items = [.. Enumerable.Range(0, LISTS_TO_THE_LIMIT + 1).SelectMany(ListOf), drafts];

        IAsyncDisposable[] watches = await Dispatcher.CreateDefault().InvokeAsync(() => Task.WhenAll(items.Select(item => feed.WatchAsync(item, signal.SignalAsync))));

        Assert.Equal(items.Length, watches.Length);
        Assert.Equal(LiveUpdateMessages.MAX_WATCHED, _hub.Joined.Count);
        int asked = _hub.Asked;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await signal.AssertNoneAsync();
        Assert.Equal(asked, _hub.Asked);
        Assert.Equal(opened + 1, _hub.Opened);
        Assert.Contains(drafts.ToGroupName(), _hub.Joined);
    }

    [Fact]
    public async Task A_full_browser_that_changes_what_it_watches_at_once_gets_all_of_the_new()
    {
        IChangeFeed feed = _workspace.Server.ChangeFeed(_workspace.Admin.Browser);
        Dispatcher dispatcher = Dispatcher.CreateDefault();
        LiveItem[] first = Enumerable.Range(0, LISTS_TO_THE_LIMIT).SelectMany(ListOf).ToArray();
        LiveItem[] second = ListOf(LISTS_TO_THE_LIMIT);
        IAsyncDisposable[] watches = await dispatcher.InvokeAsync(() => Task.WhenAll(first.Select(WatchAsync)));

        await dispatcher.InvokeAsync(() => Task.WhenAll([.. watches.Take(second.Length).Select(watch => watch.DisposeAsync().AsTask()), .. second.Select(WatchAsync)]));

        Assert.Equal(LiveUpdateMessages.MAX_WATCHED, _hub.Joined.Count);
        Assert.Subset(_hub.Joined.ToHashSet(), second.Select(item => item.ToGroupName()).ToHashSet());

        Task<IAsyncDisposable> WatchAsync(LiveItem item) => feed.WatchAsync(item, () => Task.CompletedTask);
    }

    /// <summary>The full list of tasks <paramref name="number" />, which shares none with another.</summary>
    private static LiveItem[] ListOf(int number) =>
        Enumerable.Range(1 + number * LiveUpdateMessages.MAX_ITEMS, LiveUpdateMessages.MAX_ITEMS).Select(id => new LiveItem(LiveItemKind.Task, id)).ToArray();

    private static async Task<IReadOnlyList<LiveItem>> RefusedAsync(HubConnection connection, LiveItem[] items) =>
        (await connection.InvokeAsync<WatchAnswer>(LiveUpdateMessages.WATCH_ALL, new WatchList(items, null), Ct)).Refused;

    private static Task AssertRefusedAsync(HubConnection connection, LiveItem item) =>
        Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, item, Ct));

    private void Configure(IWebHostBuilder builder)
    {
        _hub.Configure(builder);
        builder.ConfigureTestServices(services => services.Configure<HubOptions>(options => options.MaximumParallelInvocationsPerClient = CALLS_AT_ONCE));
    }

    private async Task<HubConnection> ConnectAsync()
    {
        HubConnection connection = _workspace.Server.Connect(_workspace.Admin.Browser);
        await connection.StartAsync(Ct);
        return connection;
    }
}
