using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateRetryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan PAUSE = TimeSpan.FromMilliseconds(50);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly HubTrouble _hub = new();
    private readonly ChangeSignal _signal = new();
    private readonly Dispatcher _browser = Dispatcher.CreateDefault();
    private readonly List<LiveItem> _tasks = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private IChangeFeed _feed = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, _hub.Configure);
        ArtCast cast = await ArtCast.StartAsync(_workspace);
        _mona = cast.Mona;
        long project = await _mona.CreateProjectAsync("Spring release", cast.ArtId);
        _feed = _workspace.Server.ChangeFeed(_mona.Browser);
        ChangeSignal added = new();
        await using IAsyncDisposable setup = await _feed.WatchAsync(new LiveItem(LiveItemKind.Project, project), added.SignalAsync);
        for (int number = 0; number < 3; number++)
            await added.HearAsync(async () => _tasks.Add(new LiveItem(LiveItemKind.Task, await _mona.QuickAddAsync(project, $"Frame {number}"))));

        await _feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, _mona.Id), () => Task.CompletedTask);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_list_the_hub_failed_to_take_in_is_asked_for_again_and_tells_of_a_change_made_meanwhile(bool isChanged)
    {
        int before = _hub.Asked;
        _hub.OnList = asked => asked == before ? throw new InvalidOperationException("The database is away.") : Task.CompletedTask;

        await StartAsync(_workspace.Server.Clock.GetTimestamp());
        if (isChanged)
            await _mona.RenameAsync(_tasks[1].Id, "Last frame");

        await _signal.AssertNoneAsync();
        DateTimeOffset failedAt = _workspace.Server.Clock.GetUtcNow();
        await PassUntilAsync(() => _hub.Asked > before + 1);
        Assert.InRange(_workspace.Server.Clock.GetUtcNow() - failedAt, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        if (isChanged)
            await _signal.WaitAsync();

        await _signal.AssertNoneAsync();
        await _signal.HearAsync(() => _mona.RenameAsync(_tasks[2].Id, "First frame"));
    }

    [Fact]
    public async Task A_hub_that_keeps_failing_is_asked_ever_less_often_and_not_at_all_once_nobody_watches()
    {
        _hub.OnList = _ => throw new InvalidOperationException("The database is away.");
        int before = _hub.Asked;
        IAsyncDisposable[] watches = await StartAsync(readAt: null);

        await PassAsync(TimeSpan.FromMinutes(5));
        Assert.InRange(_hub.Asked - before, 4, 9);

        await _browser.InvokeAsync(() => Task.WhenAll(watches.Select(watch => watch.DisposeAsync().AsTask())));
        int left = _hub.Asked;
        await PassAsync(TimeSpan.FromMinutes(3));
        Assert.Equal(left, _hub.Asked);
    }

    private Task<IAsyncDisposable[]> StartAsync(long? readAt) =>
        _browser.InvokeAsync(() => Task.WhenAll(_tasks.Select(task => _feed.Start(new ReadItem(task, readAt), _signal.SignalAsync).Watch)));

    /// <summary>Lets <paramref name="time" /> pass in small steps, as timers start only once what comes before them is done.</summary>
    private async Task PassAsync(TimeSpan time)
    {
        DateTimeOffset end = _workspace.Server.Clock.GetUtcNow() + time;
        await PassUntilAsync(() => _workspace.Server.Clock.GetUtcNow() >= end);
    }

    private async Task PassUntilAsync(Func<bool> isDone)
    {
        while (!isDone())
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(PAUSE, TimeProvider.System, Ct);
        }
    }
}
