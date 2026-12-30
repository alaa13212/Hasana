using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Tests.DependencyInjection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ActingComponentBaseTests : BunitContext
{
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly Connection _connection = new(TimeProvider.System);

    public ActingComponentBaseTests()
    {
        Services.AddActing();
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IConnection>(_connection);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void Loading_runs_read_and_starts_watching()
    {
        List<string> events = new();
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                events.Add("read");
                return Task.FromResult("loaded");
            })
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 1)]));

        Assert.Equal(["read"], events);
        Assert.Equal("loaded", cut.Instance.Value);
        Assert.False(cut.Instance.IsMissingNow);
        Assert.Null(cut.Instance.CurrentRefusal);
        Assert.Equal([new LiveItem(LiveItemKind.Project, 1)], _feed.Watching);
    }

    [Fact]
    public async Task A_read_without_a_connection_is_not_missing_and_is_made_again_once_there_is_one()
    {
        _connection.Lose();
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => _connection.IsOffline ? throw new RefusedException(Refusal.NoConnection) : Task.FromResult("loaded")));
        Assert.False(cut.Instance.IsMissingNow);
        Assert.Null(cut.Instance.CurrentRefusal);

        await cut.InvokeAsync(_connection.Answer);

        cut.WaitForAssertion(() => Assert.Equal("loaded", cut.Instance.Value));
    }

    [Theory]
    [InlineData(Refusal.NoConnection, null)]
    [InlineData(Refusal.ProjectChangeNotAllowed, Refusal.ProjectChangeNotAllowed)]
    public async Task Only_a_change_refused_for_no_connection_loses_its_refusal_once_there_is_one(Refusal refusal, Refusal? left)
    {
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>();
        int changeCount = 0;
        _connection.Lose();
        await cut.InvokeAsync(() => cut.Instance.RunChangeAsync(() =>
        {
            changeCount++;
            throw new RefusedException(refusal);
        }));
        Assert.Equal(refusal, cut.Instance.CurrentRefusal);

        await cut.InvokeAsync(_connection.Answer);

        Assert.Equal((left, 1), (cut.Instance.CurrentRefusal, changeCount));
    }

    [Fact]
    public void A_copy_shown_as_the_connection_comes_back_is_read_again_at_once()
    {
        int readCount = 0;
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult(readCount++ == 0 ? ReadCopy() : "loaded")));

        cut.WaitForAssertion(() => Assert.Equal("loaded", cut.Instance.Value));
        Assert.Null(cut.Instance.CopiedNow);
    }

    [Fact]
    public async Task Copies_shown_again_and_again_with_a_connection_are_read_again_only_once()
    {
        int readCount = 0;
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters.Add(component => component.OnRead, _ =>
        {
            readCount++;
            return Task.FromResult(ReadCopy());
        }));

        cut.WaitForAssertion(() => Assert.Equal(2, readCount));
        await cut.InvokeAsync(async () => await Task.Yield());

        Assert.Equal(2, readCount);
    }

    [Fact]
    public async Task What_Hasana_says_is_missing_is_no_copy_any_more()
    {
        _connection.Lose();
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => _connection.IsOffline ? Task.FromResult(ReadCopy()) : throw new RefusedException(Refusal.UnknownProject)));
        Assert.NotNull(cut.Instance.CopiedNow);

        await cut.InvokeAsync(_connection.Answer);

        cut.WaitForAssertion(() => Assert.True(cut.Instance.IsMissingNow));
        Assert.Null(cut.Instance.CopiedNow);
    }

    [Fact]
    public async Task Refused_read_marks_missing_and_a_later_successful_reload_clears_it()
    {
        bool[] shouldRefuse = [true];
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => shouldRefuse[0] ? throw new RefusedException(Refusal.UnknownProject) : Task.FromResult("back"))
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 1)]));

        Assert.True(cut.Instance.IsMissingNow);
        Assert.Equal(Refusal.UnknownProject, cut.Instance.CurrentRefusal);

        shouldRefuse[0] = false;
        await cut.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, 1)));

        Assert.False(cut.Instance.IsMissingNow);
        Assert.Null(cut.Instance.CurrentRefusal);
        Assert.Equal("back", cut.Instance.Value);
    }

    [Fact]
    public async Task Change_clears_prior_refusal_runs_in_order_and_keeps_new_refusal_across_reload()
    {
        List<string> events = new();
        bool[] shouldRefuse = [true];
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                events.Add("read");
                return Task.FromResult("data");
            })
            .Add(component => component.OnChanged, EventCallback.Factory.Create(this, () => events.Add("on-changed"))));

        events.Clear();
        await cut.InvokeAsync(() => cut.Instance.RunChangeAsync(() =>
        {
            events.Add("change");
            if (shouldRefuse[0])
                throw new RefusedException(Refusal.NotWorkspaceAdmin);

            return Task.CompletedTask;
        }));

        Assert.Equal(["change", "read", "on-changed"], events);
        Assert.Equal(Refusal.NotWorkspaceAdmin, cut.Instance.CurrentRefusal);

        shouldRefuse[0] = false;
        Refusal? refusalDuringChange = null;
        await cut.InvokeAsync(() => cut.Instance.RunChangeAsync(() =>
        {
            refusalDuringChange = cut.Instance.CurrentRefusal;
            return Task.CompletedTask;
        }));

        Assert.Null(refusalDuringChange);
        Assert.Null(cut.Instance.CurrentRefusal);
    }

    [Fact]
    public async Task Slow_earlier_load_is_cancelled_and_does_not_overwrite_newer_load()
    {
        TaskCompletionSource<string> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int callCount = 0;
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, async cancellationToken =>
            {
                callCount++;
                if (callCount == 2)
                    return await slow.Task.WaitAsync(cancellationToken);

                return callCount == 1 ? "initial" : "newer";
            }));

        Assert.Equal("initial", cut.Instance.Value);

        await cut.InvokeAsync(async () =>
        {
            Task firstLoad = cut.Instance.TriggerLoadAsync();
            await cut.Instance.TriggerLoadAsync();
            slow.SetResult("stale");
            await firstLoad;
        });

        Assert.Equal("newer", cut.Instance.Value);
    }

    [Fact]
    public async Task Close_reloads_coalesce_into_one_read()
    {
        TaskCompletionSource<string> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool[] shouldHold = [false];
        int[] readCount = [0];
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, async _ =>
            {
                readCount[0]++;
                if (shouldHold[0])
                {
                    shouldHold[0] = false;
                    return await first.Task;
                }

                return "ok";
            }));
        readCount[0] = 0;
        shouldHold[0] = true;

        await cut.InvokeAsync(async () =>
        {
            Task reload1 = cut.Instance.TriggerReloadAsync();
            Task reload2 = cut.Instance.TriggerReloadAsync();
            Task reload3 = cut.Instance.TriggerReloadAsync();
            first.SetResult("updated");
            await Task.WhenAll(reload1, reload2, reload3);
        });

        Assert.Equal(2, readCount[0]);
    }

    [Fact]
    public async Task Live_update_during_a_change_coalesces_with_the_change_reload()
    {
        int[] readCount = [0];
        TaskCompletionSource changePending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                readCount[0]++;
                return Task.FromResult("ok");
            })
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 1)]));
        readCount[0] = 0;

        await cut.InvokeAsync(async () =>
        {
            Task acting = cut.Instance.RunChangeAsync(() => changePending.Task);
            Task live = _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, 1));
            changePending.SetResult();
            await Task.WhenAll(acting, live);
        });

        Assert.Equal(1, readCount[0]);
    }

    [Fact]
    public async Task Live_update_during_a_post_change_reload_coalesces_into_one_read()
    {
        int[] readCount = [0];
        bool[] shouldHold = [false];
        TaskCompletionSource<string> reloadPending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, async _ =>
            {
                readCount[0]++;
                if (shouldHold[0])
                {
                    shouldHold[0] = false;
                    return await reloadPending.Task;
                }

                return "ok";
            })
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 1)]));
        readCount[0] = 0;
        shouldHold[0] = true;

        await cut.InvokeAsync(async () =>
        {
            Task acting = cut.Instance.RunChangeAsync(() => Task.CompletedTask);
            Task live = _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, 1));
            reloadPending.SetResult("reloaded");
            await Task.WhenAll(acting, live);
        });

        Assert.Equal(1, readCount[0]);
    }

    [Fact]
    public async Task Concurrent_watch_sync_does_not_leak_duplicate_watches()
    {
        HoldingWatchFeed holdingFeed = new();
        Services.AddSingleton<IChangeFeed>(holdingFeed);
        LiveItem item = new(LiveItemKind.Project, 1);

        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult("ok"))
            .Add(component => component.ItemsToWatch, [item]));

        await cut.InvokeAsync(async () =>
        {
            Task firstSync = cut.Instance.TriggerLoadAsync();
            cut.Render(parameters => parameters.Add(component => component.ItemsToWatch, [item]));
            holdingFeed.Release();
            await firstSync;
        });

        Assert.Equal(1, holdingFeed.WatchCalls);
        await DisposeComponentsAsync();
        Assert.Equal(0, holdingFeed.ActiveWatches);
    }

    [Fact]
    public async Task A_change_is_shown_while_other_items_are_still_being_asked_for()
    {
        int[] readCount = [0];
        LiveItem first = new(LiveItemKind.Task, 1);
        List<LiveItem> shown = [first];
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult($"read {++readCount[0]}"))
            .Add(component => component.ItemsToWatch, shown));
        _feed.Held = new TaskCompletionSource();
        shown.Add(new LiveItem(LiveItemKind.Task, 2));
        await cut.InvokeAsync(cut.Instance.TriggerReloadAsync);

        await cut.InvokeAsync(() => _feed.RaiseAsync(first));

        Assert.Equal("read 3", cut.Instance.Value);
        _feed.Held.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, _feed.Watching.Count()));
    }

    [Fact]
    public async Task What_a_read_named_is_watched_with_when_that_read_began()
    {
        LiveItem known = new(LiveItemKind.Inbox, 1);
        LiveItem named = new(LiveItemKind.Task, 1);
        List<LiveItem> shown = [known];
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult("first"))
            .Add(component => component.ItemsToWatch, shown));
        _clock.Advance(TimeSpan.FromMinutes(1));
        long began = _clock.GetTimestamp();
        cut.Render(parameters => parameters.Add(component => component.OnRead, _ =>
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            shown.Add(named);
            return Task.FromResult("second");
        }));

        await cut.InvokeAsync(cut.Instance.TriggerReloadAsync);

        Assert.Equal(new ReadItem(named, began), _feed.Reads[^1]);
        Assert.Equal([known, named], _feed.Watching);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_component_reads_and_leaves_while_its_live_updates_do_not_connect(bool isRefused)
    {
        await using ChangeFeed feed = FeedOver(new UnreachableHub(isRefused));
        Services.AddSingleton<IChangeFeed>(feed);

        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult("read"))
            .Add(component => component.ItemsToWatch, [LiveItem.ProjectList]));
        await cut.InvokeAsync(cut.Instance.TriggerLoadAsync).WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal("read", cut.Instance.Value);
        await cut.Instance.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Disposing_stops_watching()
    {
        Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => Task.FromResult("ok"))
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 5)]));

        Assert.Single(_feed.Watching);

        await DisposeComponentsAsync();

        Assert.Empty(_feed.Watching);
    }

    [Fact]
    public async Task What_a_component_gets_to_keep_after_it_left_is_disposed_at_once()
    {
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>();
        ProbeComponent probe = cut.Instance;
        bool[] isDisposed = [false, false];

        probe.Keep(new StopWatching(() => isDisposed[0] = true));
        Assert.False(isDisposed[0]);
        await DisposeComponentsAsync();
        Assert.True(isDisposed[0]);

        probe.Keep(new StopWatching(() => isDisposed[1] = true));
        Assert.True(isDisposed[1]);
    }

    [Fact]
    public void A_component_reads_once_for_one_source_and_its_inputs_and_again_when_either_changes()
    {
        int[] readCount = [0];
        object source = new();
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                readCount[0]++;
                return Task.FromResult("ok");
            })
            .Add(component => component.Source, source)
            .Add(component => component.Input, 1L));
        Assert.Equal(1, readCount[0]);

        cut.Render(parameters => parameters.Add(component => component.Source, source).Add(component => component.Input, 1L));
        Assert.Equal(1, readCount[0]);

        cut.Render(parameters => parameters.Add(component => component.Input, 2L));
        Assert.Equal(2, readCount[0]);

        cut.Render(parameters => parameters.Add(component => component.Source, new object()));
        Assert.Equal(3, readCount[0]);
    }

    [Fact]
    public async Task A_late_answer_for_an_earlier_source_is_dropped()
    {
        TaskCompletionSource<string> late = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue<Task<string>> answers = new([late.Task, Task.FromResult("second")]);
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, cancellationToken => answers.Dequeue().WaitAsync(cancellationToken))
            .Add(component => component.Source, new object()));

        cut.Render(parameters => parameters.Add(component => component.Source, new object()));
        await cut.InvokeAsync(() => late.SetResult("first"));

        Assert.Equal("second", cut.Instance.Value);
        Assert.Empty(answers);
    }

    [Fact]
    public async Task A_reload_asked_for_while_a_change_that_reloads_nothing_runs_is_made_after_it()
    {
        int[] readCount = [0];
        TaskCompletionSource changePending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                readCount[0]++;
                return Task.FromResult("ok");
            }));
        readCount[0] = 0;

        await cut.InvokeAsync(() => cut.Instance.RunChangeAsync(() => Task.CompletedTask, false));
        Assert.Equal(0, readCount[0]);

        await cut.InvokeAsync(async () =>
        {
            Task acting = cut.Instance.RunChangeAsync(() => changePending.Task, false);
            Task reload = cut.Instance.TriggerReloadAsync();
            Assert.Equal(0, readCount[0]);
            changePending.SetResult();
            await Task.WhenAll(acting, reload);
        });
        Assert.Equal(1, readCount[0]);

        await cut.InvokeAsync(() => cut.Instance.RunChangeAsync(() => Task.CompletedTask, false));
        Assert.Equal(1, readCount[0]);
    }

    [Fact]
    public async Task A_change_that_reloads_nothing_is_not_refused_for_a_live_update_of_what_it_deleted()
    {
        bool[] isDeleted = [false];
        Refusal? refusalAfterChange = Refusal.UnknownProject;
        TaskCompletionSource deletePending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IRenderedComponent<ProbeComponent> cut = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ => isDeleted[0] ? throw new RefusedException(Refusal.UnknownProject) : Task.FromResult("ok"))
            .Add(component => component.ItemsToWatch, [new LiveItem(LiveItemKind.Project, 1)]));

        await cut.InvokeAsync(async () =>
        {
            Task deleting = DeleteAsync();
            isDeleted[0] = true;
            Task live = _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, 1));
            deletePending.SetResult();
            await Task.WhenAll(deleting, live);
        });

        Assert.Null(refusalAfterChange);
        Assert.True(cut.Instance.IsMissingNow);

        async Task DeleteAsync()
        {
            await cut.Instance.RunChangeAsync(() => deletePending.Task, false);
            refusalAfterChange = cut.Instance.CurrentRefusal;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_change_is_read_once_whether_or_not_the_parent_hands_down_a_new_source(bool isNewHandedDown)
    {
        int[] readCount = [0];
        IRenderedComponent<ProbeComponent>[] shown = new IRenderedComponent<ProbeComponent>[1];
        shown[0] = Render<ProbeComponent>(parameters => parameters
            .Add(component => component.OnRead, _ =>
            {
                readCount[0]++;
                return Task.FromResult("ok");
            })
            .Add(component => component.Source, new object())
            .Add(component => component.OnChanged, EventCallback.Factory.Create(this, () =>
            {
                if (isNewHandedDown)
                    shown[0].Render(handed => handed.Add(component => component.Source, new object()));
            })));
        readCount[0] = 0;

        await shown[0].InvokeAsync(() => shown[0].Instance.RunChangeAsync(() => Task.CompletedTask));

        Assert.Equal(1, readCount[0]);
    }

    private static string ReadCopy()
    {
        CopyReading.Note(DefaultServerAnswers.POSTED);
        return "copy";
    }

    private ChangeFeed FeedOver(HttpMessageHandler network)
    {
        Uri hub = new("http://localhost/hubs/changes");
        return new ChangeFeed(hub, () => new HubConnectionBuilder().WithUrl(hub, options => options.HttpMessageHandlerFactory = _ => network).Build(), () => { }, new Connection(_clock), _clock, NullLogger<ChangeFeed>.Instance);
    }

    private sealed class HoldingWatchFeed : IChangeFeed
    {
        public event EventHandler? Heard
        {
            add { }
            remove { }
        }

        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _watchCalls;
        private int _activeWatches;

        public int WatchCalls => _watchCalls;

        public int ActiveWatches => _activeWatches;

        public void Release() => _gate.TrySetResult();

        public async Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged)
        {
            Interlocked.Increment(ref _watchCalls);
            await _gate.Task;
            Interlocked.Increment(ref _activeWatches);
            return new WatchHandle(this);
        }

        public StartedWatch Start(ReadItem read, Func<Task> onChanged)
        {
            Task<IAsyncDisposable> watch = WatchAsync(read.Item, onChanged);
            return new StartedWatch(watch, watch);
        }

        private sealed class WatchHandle(HoldingWatchFeed owner) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                Interlocked.Decrement(ref owner._activeWatches);
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class ProbeComponent : ActingComponentBase
    {
        [Parameter]
        public Func<CancellationToken, Task<string>> OnRead { get; set; } = _ => Task.FromResult(string.Empty);

        [Parameter]
        public IReadOnlyList<LiveItem> ItemsToWatch { get; set; } = [];

        [Parameter]
        public object? Source { get; set; }

        [Parameter]
        public long Input { get; set; }

        public string Value { get; private set; } = string.Empty;

        public bool IsMissingNow => IsMissing;

        public DateTimeOffset? CopiedNow => CopiedAt;

        public Refusal? CurrentRefusal => Refusal;

        protected override IEnumerable<LiveItem> Watching => ItemsToWatch;

        protected override ReadSource? LoadsFor => Source is null ? null : new ReadSource(Source, Input);

        public Task TriggerLoadAsync() => LoadAsync();

        public Task TriggerReloadAsync() => ReloadAsync();

        public void Keep(IAsyncDisposable owned) => DisposeWithComponent(owned);

        public Task RunChangeAsync(Func<Task> change, bool shouldReload = true) => ActAsync(change, shouldReload);

        protected override Task OnInitializedAsync() => Source is null ? LoadAsync() : Task.CompletedTask;

        protected override async Task ReadAsync(CancellationToken cancellationToken) =>
            Value = await OnRead(cancellationToken);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, Value);
            builder.CloseElement();
        }
    }

    /// <summary>A network that refuses every request to the hub, or never answers one.</summary>
    private sealed class UnreachableHub(bool isRefused) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!isRefused)
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);

            throw new HttpRequestException("The hub refused the connection.");
        }
    }
}
