using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ActingComponentBaseTests : BunitContext
{
    private readonly StubChangeFeed _feed = new();

    public ActingComponentBaseTests() => Services.AddSingleton<IChangeFeed>(_feed);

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

    private sealed class HoldingWatchFeed : IChangeFeed
    {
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

        public string Value { get; private set; } = string.Empty;

        public bool IsMissingNow => IsMissing;

        public Refusal? CurrentRefusal => Refusal;

        protected override IEnumerable<LiveItem> Watching => ItemsToWatch;

        public Task TriggerLoadAsync() => LoadAsync();

        public Task TriggerReloadAsync() => ReloadAsync();

        public void Keep(IAsyncDisposable owned) => DisposeWithComponent(owned);

        public Task RunChangeAsync(Func<Task> change) => ActAsync(change);

        protected override Task OnInitializedAsync() => LoadAsync();

        protected override async Task ReadAsync(CancellationToken cancellationToken) =>
            Value = await OnRead(cancellationToken);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, Value);
            builder.CloseElement();
        }
    }
}
