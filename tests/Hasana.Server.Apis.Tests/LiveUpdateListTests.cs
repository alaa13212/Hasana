using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateListTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        ArtCast cast = await ArtCast.StartAsync(await _queries.StartWorkspaceAsync(postgres));
        (_workspace, _art, _mona) = (cast.Workspace, cast.ArtId, cast.Mona);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_list_refuses_exactly_what_asking_for_each_item_refuses()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Layla Farouk", (_art, TeamRole.Guest));
        TestWorkspace.Member holder = await _workspace.AddPersonAsync("Rami Khoury");
        TestWorkspace.Member deactivated = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
        long secret = await _mona.CreateProjectAsync("Budget", (_art, ItemVisibility.Private));
        long gone = await _mona.CreateProjectAsync("Autumn release", _art);
        long open = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long hidden = await _mona.QuickAddAsync(secret, "Agree the budget");
        long held = await _mona.QuickAddAsync(secret, "Ask for quotes");
        long heldSubtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = held, Name = "Call the printer" }, Ct);
        long deleted = await _mona.QuickAddAsync(_project, "Ink the hero");
        long left = await _mona.QuickAddAsync(gone, "Rake the leaves");
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(deleted, Ct);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        long roadmap = await CreatePortfolioAsync(lead, new NewPortfolioForm { Name = "Roadmap", TeamId = _art });
        long budgets = await CreatePortfolioAsync(lead, new NewPortfolioForm { Name = "Budgets", TeamId = _art, Visibility = ItemVisibility.Private });
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            long[] assigned = [held, deleted, left];
            await db.Tasks.IgnoreQueryFilters().Where(task => assigned.Contains(task.Id)).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.AssigneeId, holder.Id), Ct);
            await db.Projects.Where(project => project.Id == gone).ExecuteUpdateAsync(setters => setters.SetProperty(project => project.DeletedAt, _workspace.Server.Clock.GetUtcNow()).SetProperty(project => project.DeletedById, _mona.Id), Ct);
        }

        LiveItem[] items =
        [
            .. new[] { open, hidden, held, heldSubtask, deleted, left, TestWorkspace.UNKNOWN_ID }.Select(id => new LiveItem(LiveItemKind.Task, id)),
            .. new[] { _project, secret, gone, TestWorkspace.UNKNOWN_ID }.SelectMany(id => new[] { LiveItemKind.Project, LiveItemKind.ProjectFields, LiveItemKind.ProjectTags }.Select(kind => new LiveItem(kind, id))),
            .. new[] { roadmap, budgets, TestWorkspace.UNKNOWN_ID }.Select(id => new LiveItem(LiveItemKind.Portfolio, id)),
        ];
        Dictionary<TestWorkspace.Member, HubConnection> connections = new();
        foreach (TestWorkspace.Member reader in new[] { _workspace.Admin, _mona, guest, holder, deactivated })
        {
            connections[reader] = _workspace.Server.Connect(reader.Browser);
            await connections[reader].StartAsync(Ct);
        }

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(deactivated.Id, Ct);

        foreach (HubConnection connection in connections.Values)
            Assert.Equal(await RefusedOneByOneAsync(connection, items), await RefusedAsync(connection, items));

        long[] tasksRefusedToGuest = TasksIn(await RefusedAsync(connections[guest], items));
        long[] tasksRefusedToHolder = TasksIn(await RefusedAsync(connections[holder], items));
        Assert.Equal([hidden, held, heldSubtask, deleted, left, TestWorkspace.UNKNOWN_ID], tasksRefusedToGuest);
        Assert.Equal([hidden, deleted, left, TestWorkspace.UNKNOWN_ID], tasksRefusedToHolder);
        Assert.Equal([budgets, TestWorkspace.UNKNOWN_ID], (await RefusedAsync(connections[guest], items)).Where(item => item.Kind == LiveItemKind.Portfolio).Select(item => item.Id));
        foreach (HubConnection connection in connections.Values)
            await connection.DisposeAsync();
    }

    [Fact]
    public async Task What_a_list_names_is_heard_of_until_it_is_left_and_what_it_was_refused_is_not()
    {
        long secret = await _mona.CreateProjectAsync("Budget", (_art, ItemVisibility.Private));
        long open = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long hidden = await _mona.QuickAddAsync(secret, "Agree the budget");
        LiveItem[] items = [new(LiveItemKind.Task, hidden), new(LiveItemKind.Task, open)];
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Rami Khoury");
        await using HubConnection connection = _workspace.Server.Connect(outsider.Browser);
        ChangeSignal onOpen = new();
        ChangeSignal onHidden = new();
        connection.On<LiveItem>(LiveUpdateMessages.CHANGED, item => item.Id == open ? onOpen.SignalAsync() : onHidden.SignalAsync());
        await connection.StartAsync(Ct);

        Assert.Equal([items[0]], await RefusedAsync(connection, items));
        await _mona.RenameAsync(hidden, "Agree the budget again");
        await _mona.RenameAsync(open, "Sketch the villain");
        await onOpen.WaitAsync();
        await onHidden.AssertNoneAsync();

        await connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, items, Ct);
        await onOpen.DrainAsync();
        await _mona.RenameAsync(open, "Sketch the crowd");
        await onOpen.AssertNoneAsync();
    }

    [Fact]
    public async Task A_change_that_names_a_project_and_the_project_list_names_the_list_last()
    {
        LiveItem project = new(LiveItemKind.Project, _project);
        await using HubConnection connection = _workspace.Server.Connect(_mona.Browser);
        bool isProjectHeard = false;
        ChangeSignal onListAfterProject = new();
        connection.On<LiveItem>(LiveUpdateMessages.CHANGED, item =>
        {
            isProjectHeard |= item == project;
            return isProjectHeard && item == LiveItem.ProjectList ? onListAfterProject.SignalAsync() : Task.CompletedTask;
        });
        await connection.StartAsync(Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, LiveItem.ProjectList, Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, project, Ct);

        await _workspace.Server.Services.GetRequiredService<IChangePublisher>().PublishAsync([LiveItem.ProjectList, project], Ct);

        await onListAfterProject.WaitAsync();
    }

    [Fact]
    public async Task A_list_that_is_too_long_or_names_another_kind_of_item_is_refused()
    {
        await using HubConnection connection = _workspace.Server.Connect(_mona.Browser);
        await connection.StartAsync(Ct);
        LiveItem[] tooMany = Enumerable.Range(1, LiveUpdateMessages.MAX_ITEMS + 1).Select(id => new LiveItem(LiveItemKind.Task, id)).ToArray();

        foreach (LiveItem[] items in new[] { tooMany, [LiveItem.GoalList] })
        {
            await Assert.ThrowsAsync<HubException>(() => WatchAsync(connection, new WatchList(items, null)));
            await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, items, Ct));
        }
    }

    [Fact]
    public async Task The_longest_list_of_the_highest_ids_is_taken()
    {
        await using HubConnection connection = _workspace.Server.Connect(_mona.Browser);
        await connection.StartAsync(Ct);
        LiveItem[] items = Enumerable.Range(0, LiveUpdateMessages.MAX_ITEMS).Select(number => new LiveItem(LiveItemKind.ProjectFields, long.MaxValue - number)).ToArray();

        Assert.Equal(items, await RefusedAsync(connection, items));
    }

    [Fact]
    public async Task The_rights_to_a_whole_list_are_read_in_one_query()
    {
        LiveItem[] items = await AddTasksAsync(40);
        await using HubConnection connection = _workspace.Server.Connect(_mona.Browser);
        await connection.StartAsync(Ct);

        int queries = await _queries.OfAsync(() => RefusedAsync(connection, items));

        Assert.Equal(1, _queries.OfTable("tasks"));
        Assert.InRange(queries, 1, items.Length / 2);
    }

    [Fact]
    public async Task A_list_is_answered_with_what_changed_since_it_was_read_among_what_the_person_may_read()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        long secret = await cast.Mona.CreateProjectAsync("Budget", (cast.ArtId, ItemVisibility.Private));
        IChangeFeed feed = workspace.Server.ChangeFeed(cast.Mona.Browser);
        List<LiveItem> added = new();
        ChangeSignal sent = new();
        await using IAsyncDisposable ofProject = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, project), sent.SignalAsync);
        await using IAsyncDisposable ofSecret = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, secret), sent.SignalAsync);
        foreach (long place in new[] { project, project, secret })
            await sent.HearAsync(async () => added.Add(new LiveItem(LiveItemKind.Task, await cast.Mona.QuickAddAsync(place, "Sketch the hero"))));

        LiveItem[] items = added.ToArray();
        TestWorkspace.Member outsider = await workspace.AddPersonAsync("Rami Khoury");
        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        foreach (LiveItem changed in items.Skip(1))
            await sent.HearAsync(() => cast.Mona.RenameAsync(changed.Id, "Ink the villain"));

        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await using HubConnection connection = workspace.Server.Connect(outsider.Browser);
        await connection.StartAsync(Ct);

        Assert.Equal([items[1]], (await WatchAsync(connection, new WatchList(items, TimeSpan.FromMinutes(1)))).Changed);
        Assert.Empty((await WatchAsync(connection, new WatchList(items, TimeSpan.Zero))).Changed);
        Assert.Empty((await WatchAsync(connection, new WatchList(items, null))).Changed);
        Assert.Equal([items[0], items[1]], (await WatchAsync(connection, new WatchList(items, TimeSpan.MaxValue))).Changed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task A_change_made_between_the_read_and_the_watch_is_heard_of(int count)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        IChangeFeed feed = workspace.Server.ChangeFeed(cast.Mona.Browser);
        List<(long TaskId, ChangeSignal Signal)> shown = new();
        ChangeSignal added = new();
        await using IAsyncDisposable setup = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, project), added.SignalAsync);
        for (int number = 0; number < count; number++)
            await added.HearAsync(async () => shown.Add((await cast.Mona.QuickAddAsync(project, "Sketch the hero"), new ChangeSignal())));

        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        await using IAsyncDisposable open = await feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, cast.Mona.Id), () => Task.CompletedTask);
        long readAt = workspace.Server.Clock.GetTimestamp();

        await cast.Mona.RenameAsync(shown[^1].TaskId, "Last frame");
        IAsyncDisposable[] watches = await Dispatcher.CreateDefault().InvokeAsync(() => Task.WhenAll(
            shown.Select(task => feed.Start(new ReadItem(new LiveItem(LiveItemKind.Task, task.TaskId), readAt), task.Signal.SignalAsync).Watch)));

        await shown[^1].Signal.WaitAsync();
        foreach ((_, ChangeSignal signal) in shown.SkipLast(1))
            await signal.AssertNoneAsync();

        foreach (IAsyncDisposable watch in watches)
            await watch.DisposeAsync();
    }

    [Fact]
    public async Task A_page_asks_for_all_its_items_in_one_message_again_after_its_connection_broke_and_leaves_them_in_one()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        List<long> tasks = new();
        for (int number = 0; number < 20; number++)
            tasks.Add(await cast.Mona.QuickAddAsync(project, $"Frame {number}"));

        BreakableNetwork network = new();
        IChangeFeed feed = workspace.Server.ChangeFeedThrough(cast.Mona.Browser, network);
        ChangeSignal signal = new();
        Dispatcher browser = Dispatcher.CreateDefault();
        await using IAsyncDisposable open = await feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, cast.Mona.Id), () => Task.CompletedTask);

        IAsyncDisposable[] watches = await browser.InvokeAsync(() => Task.WhenAll(tasks.Select(taskId => feed.WatchAsync(new LiveItem(LiveItemKind.Task, taskId), signal.SignalAsync))));

        Assert.Equal(1, network.CountSent(MessageOf(LiveUpdateMessages.WATCH_ALL)));
        await signal.HearAsync(() => cast.Mona.RenameAsync(tasks[^1], "Last frame"));

        await signal.DrainAsync();
        workspace.Server.Clock.Advance(RECHECK);
        await signal.WaitAsync();
        Assert.Equal(2, network.CountSent(MessageOf(LiveUpdateMessages.WATCH_ALL)));
        await signal.HearAsync(() => cast.Mona.RenameAsync(tasks[0], "First frame"));

        await browser.InvokeAsync(() => Task.WhenAll(watches.Select(watch => watch.DisposeAsync().AsTask())));
        await network.WaitForSentAsync(MessageOf(LiveUpdateMessages.UNWATCH_ALL));
        Assert.Equal(1, network.CountSent(MessageOf(LiveUpdateMessages.UNWATCH_ALL)));
        Assert.Equal(0, network.CountSent(MessageOf(LiveUpdateMessages.UNWATCH)));
    }

    [Fact]
    public async Task An_item_left_and_watched_again_at_once_is_still_heard_of()
    {
        LiveItem[] items = await AddTasksAsync(3);
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        ChangeSignal signal = new();
        Dispatcher browser = Dispatcher.CreateDefault();
        IAsyncDisposable[] first = await browser.InvokeAsync(() => Task.WhenAll(items.Select(item => feed.WatchAsync(item, () => Task.CompletedTask))));

        IAsyncDisposable[] second = await browser.InvokeAsync(() =>
        {
            Task left = Task.WhenAll(first.Select(watch => watch.DisposeAsync().AsTask()));
            Task<IAsyncDisposable[]> watched = Task.WhenAll(items.Select(item => feed.WatchAsync(item, signal.SignalAsync)));
            return Task.WhenAll(left, watched).ContinueWith(_ => watched, Ct, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        });

        await _mona.RenameAsync(items[1].Id, "Sketch the villain");
        await signal.WaitAsync();
        foreach (IAsyncDisposable watch in second)
            await watch.DisposeAsync();
    }

    private static string MessageOf(string target) => $"\"target\":\"{target}\"";

    private static long[] TasksIn(IEnumerable<LiveItem> items) => items.Where(item => item.Kind == LiveItemKind.Task).Select(item => item.Id).ToArray();

    private static async Task<IReadOnlyList<LiveItem>> RefusedAsync(HubConnection connection, LiveItem[] items) => (await WatchAsync(connection, new WatchList(items, null))).Refused;

    private static Task<WatchAnswer> WatchAsync(HubConnection connection, WatchList list) => connection.InvokeAsync<WatchAnswer>(LiveUpdateMessages.WATCH_ALL, list, Ct);

    private static async Task<List<LiveItem>> RefusedOneByOneAsync(HubConnection connection, LiveItem[] items)
    {
        List<LiveItem> refused = new();
        foreach (LiveItem item in items)
        {
            try
            {
                await connection.InvokeAsync(LiveUpdateMessages.WATCH, item, Ct);
            }
            catch (HubException)
            {
                refused.Add(item);
            }
        }

        return refused;
    }

    private Task<long> CreatePortfolioAsync(TestWorkspace.Member lead, NewPortfolioForm form) => _workspace.Server.Api<IPortfolioService>(lead.Browser).CreatePortfolioAsync(form, Ct);

    private async Task<LiveItem[]> AddTasksAsync(int count)
    {
        List<LiveItem> items = new();
        for (int number = 0; number < count; number++)
            items.Add(new LiveItem(LiveItemKind.Task, await _mona.QuickAddAsync(_project, $"Frame {number}")));

        return items.ToArray();
    }
}
