using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateStartTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan SOON = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BreakableNetwork _network = new();
    private readonly ChangeSignal _signal = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private IChangeFeed _feed = null!;
    private LiveItem _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.WebOnly);
        ArtCast cast = await ArtCast.StartAsync(_workspace);
        _mona = cast.Mona;
        long project = await _mona.CreateProjectAsync("Spring release", cast.ArtId);
        ChangeSignal added = new();
        await using IAsyncDisposable setup = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, project), added.SignalAsync);
        await added.HearAsync(async () => _task = new LiveItem(LiveItemKind.Task, await _mona.QuickAddAsync(project, "Sketch the hero")));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        _feed = _workspace.Server.ChangeFeedThrough(_mona.Browser, _network);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_connection_that_comes_up_late_tells_of_a_change_made_meanwhile_and_of_nothing_else(bool isChanged)
    {
        _network.Held = new TaskCompletionSource();

        StartedWatch started = Start(readAt: null);

        Assert.True(started.Ready.IsCompletedSuccessfully);
        Assert.False(started.Watch.IsCompleted);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await using IAsyncDisposable watch = await AssertToldAsync(started, isChanged);
        await _signal.HearAsync(() => _mona.RenameAsync(_task.Id, "Sketch the crowd"));
    }

    [Fact]
    public async Task A_connection_that_was_refused_holds_nothing_up_and_reads_again_once_it_is_open()
    {
        _network.IsBroken = true;

        StartedWatch started = Start(readAt: null);

        Assert.True(started.Ready.IsCompletedSuccessfully);
        await using IAsyncDisposable watch = await started.Watch.WaitAsync(SOON, Ct);
        await _mona.RenameAsync(_task.Id, "Sketch the villain");
        await _signal.AssertNoneAsync();
        _network.IsBroken = false;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _signal.WaitAsync();
        await _signal.HearAsync(() => _mona.RenameAsync(_task.Id, "Sketch the crowd"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_watch_the_hub_is_slow_to_take_in_holds_a_read_up_for_a_second_and_tells_of_a_change_made_meanwhile(bool isChanged)
    {
        await using IAsyncDisposable open = await WatchDraftsAsync();
        _network.Held = new TaskCompletionSource();

        StartedWatch started = Start(readAt: null);

        Assert.False(started.Ready.IsCompleted);
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        await started.Ready.WaitAsync(SOON, Ct);
        await using IAsyncDisposable watch = await AssertToldAsync(started, isChanged);
    }

    [Fact]
    public async Task What_another_component_heard_of_since_the_read_began_is_told_at_once()
    {
        ChangeSignal other = new();
        await using IAsyncDisposable watched = await _feed.WatchAsync(_task, other.SignalAsync);
        long readAt = _workspace.Server.Clock.GetTimestamp();
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        await other.HearAsync(() => _mona.RenameAsync(_task.Id, "Sketch the villain"));
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));

        await using IAsyncDisposable late = await Start(readAt).Watch;
        await _signal.WaitAsync();

        await using IAsyncDisposable later = await Start(_workspace.Server.Clock.GetTimestamp()).Watch;
        await _signal.AssertNoneAsync();
    }

    [Fact]
    public async Task A_component_whose_items_take_several_messages_reads_again_once()
    {
        await using IAsyncDisposable open = await WatchDraftsAsync();
        long readAt = _workspace.Server.Clock.GetTimestamp();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        LiveItem[] items = [_task, LiveItem.ProjectList, new(LiveItemKind.Inbox, _mona.Id)];

        IAsyncDisposable[] watches = await Dispatcher.CreateDefault().InvokeAsync(() => Task.WhenAll(items.Select(item => _feed.Start(new ReadItem(item, readAt), _signal.SignalAsync).Watch)));

        await _signal.WaitAsync();
        await _signal.AssertNoneAsync();
        foreach (IAsyncDisposable watch in watches)
            await watch.DisposeAsync();
    }

    private StartedWatch Start(long? readAt) => _feed.Start(new ReadItem(_task, readAt), _signal.SignalAsync);

    private Task<IAsyncDisposable> WatchDraftsAsync() => _feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, _mona.Id), () => Task.CompletedTask);

    /// <summary>Fails unless a watch held up tells of a change made meanwhile, when <paramref name="isChanged" />, and of nothing else once it is let through.</summary>
    private async Task<IAsyncDisposable> AssertToldAsync(StartedWatch started, bool isChanged)
    {
        if (isChanged)
            await _mona.RenameAsync(_task.Id, "Sketch the villain");

        await _signal.AssertNoneAsync();
        TaskCompletionSource held = _network.Held!;
        _network.Held = null;
        held.SetResult();
        IAsyncDisposable watch = await started.Watch.WaitAsync(SOON, Ct);
        if (isChanged)
            await _signal.WaitAsync();

        await _signal.AssertNoneAsync();
        return watch;
    }
}
