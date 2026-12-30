using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Reading;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>A screen or part of one that loads its data, watches live updates, runs changes and shows refusals.</summary>
public abstract class ActingComponentBase : ComponentBase, IAsyncDisposable
{
    /// <summary>The shortest time that the changes of <see cref="WatchingGathered" /> are gathered before they are read.</summary>
    private static readonly TimeSpan GATHERING = TimeSpan.FromSeconds(3);

    /// <summary>How much longer than <see cref="GATHERING" /> they are gathered at the most, for a time drawn anew each time.</summary>
    private static readonly TimeSpan GATHERING_SPREAD = TimeSpan.FromSeconds(3);

    private readonly Dictionary<LiveItem, Task<IAsyncDisposable>> _watches = new();
    private readonly List<IAsyncDisposable> _ownedUntilDisposed = new();
    private CancellationTokenSource? _loadCancellation;
    /// <summary>Completes when the watches that new parameters started let the component read.</summary>
    private Task _watchesOfParameters = Task.CompletedTask;
    private Task? _inFlightLoad;
    private Task? _pendingReload;
    private TaskCompletionSource? _actingFinished;
    private long _loadVersion;
    private bool _isLoadRefusal;
    private bool _isDisposed;
    private bool _isReloadOwed;
    private bool _isAwaitingConnection;
    private bool _isReadAgainAtOnce;
    private bool _isGathering;
    /// <summary>The number of the last read begun when a gathered change was last heard of.</summary>
    private long _gatheredAfter;
    /// <summary>The read of what is shown; null before the first.</summary>
    private RecentReading? _shownRead;
    private ConnectionReturn? _connectionReturn;
    private ReadSource? _readFor;
    private CopyReading? _reading;
    private CopyReading? _late;
    private CopyReading? _answered;

    /// <summary>Runs after a change was made, so the page reads what changed again.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>What the last load or change was refused for; null when it was accepted.</summary>
    protected Refusal? Refusal => Refused?.Reason;

    /// <summary>What the last load or change was refused with, which may name people; null when it was accepted.</summary>
    protected RefusedException? Refused { get; private set; }

    /// <summary>Whether the last load was refused, meaning the item is missing or out of sight.</summary>
    protected bool IsMissing { get; private set; }

    /// <summary>When the stored copy that the last load showed was made; null when Hasana answered.</summary>
    protected DateTimeOffset? CopiedAt { get; private set; }

    /// <summary>Whether the component has left the screen.</summary>
    protected bool HasLeft => _isDisposed;

    /// <summary>The live items this component watches while it stays on screen.</summary>
    protected virtual IEnumerable<LiveItem> Watching => [];

    /// <summary>The live items it watches besides, which many people's work changes: the changes of a few seconds lead to one read.</summary>
    protected virtual IEnumerable<LiveItem> WatchingGathered => [];

    /// <summary>Whether it reads again once the organisation's day changes; unless it says otherwise, whether it watches live items.</summary>
    protected virtual bool IsReadOnNewDay => Watching.Concat(WatchingGathered).Any();

    /// <summary>What the data is read for: it is read once for each new source the parent hands down; null for a component that says itself when to read.</summary>
    protected virtual ReadSource? LoadsFor => null;

    /// <summary>Whether something it shows for the first time is shown at once as this browser read it lately, until Hasana answers.</summary>
    protected virtual bool ShouldShowRecent => true;

    [Inject]
    private IChangeFeed Feed { get; set; } = null!;

    [Inject]
    private IConnection Connection { get; set; } = null!;

    [Inject]
    private IOrganisationCalendar Days { get; set; } = null!;

    [Inject]
    private IShortcuts Toasts { get; set; } = null!;

    [Inject]
    private IStringLocalizer<Strings> Words { get; set; } = null!;

    /// <summary>What screens showed lately.</summary>
    [Inject]
    protected IShownBefore Before { get; set; } = null!;

    [Inject]
    private TimeProvider Clock { get; set; } = null!;

    public virtual async ValueTask DisposeAsync()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        Connection.Changed -= ReloadOnReturn;
        _connectionReturn?.Dispose();
        Days.DayChanged -= ReadForNewDay;
        CancelInFlightLoad();
        foreach (IAsyncDisposable owned in _ownedUntilDisposed)
            await owned.DisposeAsync();

        foreach (Task<IAsyncDisposable> watch in _watches.Values)
            _ = watch.StopAsync();

        _watches.Clear();
        GC.SuppressFinalize(this);
    }

    protected override async Task OnParametersSetAsync()
    {
        Task read = ReadForNewSourceAsync();
        _watchesOfParameters = Task.WhenAll(_watchesOfParameters, SyncWatchesAsync());
        if (!ShouldShowRecent)
            await _watchesOfParameters;

        await read;
    }

    /// <summary>Reads the component's data from the server.</summary>
    protected virtual Task ReadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Keeps <paramref name="owned" /> until the component leaves the screen, then disposes it; at once when the component has left already.</summary>
    protected T DisposeWithComponent<T>(T owned) where T : IAsyncDisposable
    {
        if (_isDisposed)
            _ = owned.DisposeAsync().AsTask();
        else
            _ownedUntilDisposed.Add(owned);

        return owned;
    }

    /// <summary>Clears any earlier refusal or missing state, cancels any earlier load and reads anew.</summary>
    protected Task LoadAsync()
    {
        Refused = null;
        _isLoadRefusal = false;
        IsMissing = false;
        return RunFirstLoadAsync();
    }

    /// <summary>Reads the component's data again, coalescing reloads that arrive while a change or another load is running.</summary>
    protected Task ReloadAsync()
    {
        if (_isDisposed)
            return Task.CompletedTask;

        if (_actingFinished is { } acting)
        {
            _isReloadOwed = true;
            return ReloadIfOwedAfterAsync(acting.Task);
        }

        if (_inFlightLoad is null)
            return RunReloadAsync();

        if (_pendingReload is { } pending)
            return pending;

        _pendingReload = QueueReloadAfterInFlightAsync(_loadVersion);
        return _pendingReload;
    }

    /// <summary>Reads the component's data again once <paramref name="undoing" /> has undone a change of it.</summary>
    protected Task ReadAfterAsync(Task undoing) => ReadAfterAsync(undoing, ReloadAsync);

    /// <summary>Runs <paramref name="read" /> once <paramref name="undoing" /> has undone a change of what it reads.</summary>
    protected async Task ReadAfterAsync(Task undoing, Func<Task> read)
    {
        await undoing;
        await InvokeAsync(read);
    }

    /// <summary>
    ///     Runs <paramref name="change" />, keeps the reason it is refused for, if any, which is said on whatever page shows once the component has left, reads the changed data once and tells its parent.
    ///     With <paramref name="shouldReload" /> false, only a reload asked for meanwhile is made, after the change has returned.
    /// </summary>
    protected async Task ActAsync(Func<Task> change, bool shouldReload = true)
    {
        _reading?.Forget();
        Refused = null;
        _isLoadRefusal = false;
        TaskCompletionSource acting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _actingFinished = acting;
        bool isReadByParent = _readFor is not null && OnChanged.HasDelegate;
        long changedVersion;
        try
        {
            try
            {
                await change();
            }
            catch (RefusedException refused)
            {
                Keep(refused);
                if (_isDisposed)
                    Toasts.Say(Words["ChangeTakenBack", Words.Words(refused)]);
                else
                    StateHasChanged();
            }

            _reading?.Forget();
            changedVersion = _loadVersion;
            if (shouldReload && !isReadByParent)
                await RunReloadAsync();

            if (shouldReload)
                _isReloadOwed = false;
        }
        finally
        {
            if (_actingFinished == acting)
                _actingFinished = null;
        }

        try
        {
            await OnChanged.InvokeAsync();
            if (shouldReload && isReadByParent)
                await ReloadUnlessReadSinceAsync(changedVersion);
        }
        finally
        {
            acting.TrySetResult();
        }
    }

    /// <summary>Makes <paramref name="change" />, and says whether it was accepted as soon as that is known, before the page has read anew.</summary>
    protected async Task<bool> IsAcceptedAsync(Func<Task> change, bool shouldReload = true)
    {
        TaskCompletionSource<bool> accepted = new();
        RunAside(() => ActAsync(async () =>
        {
            try
            {
                await change();
                accepted.TrySetResult(true);
            }
            finally
            {
                accepted.TrySetResult(false);
            }
        }, shouldReload));
        return await accepted.Task;
    }

    /// <summary>Has <paramref name="read" /> read more of what is shown, and keeps the reason it is refused for, if any, beside what shows already.</summary>
    protected async Task ReadMoreAsync(Func<Task> read)
    {
        Refused = null;
        _isLoadRefusal = false;
        try
        {
            await read();
        }
        catch (RefusedException refused)
        {
            Keep(refused);
        }
    }

    /// <summary>Runs <paramref name="work" /> without holding up what asked for it, such as a button that waits until its click is dealt with.</summary>
    protected void RunAside(Func<Task> work) => _ = RunAsideAsync(work);

    /// <summary>Reads a Form being filled in again, keeping the reason that is refused for, if any, and takes it over when it was changed meanwhile; whether it was.</summary>
    protected async Task<bool> TakeLatestAsync<TForm>(LatestForm<TForm> form)
    {
        bool isChanged = false;
        await ActAsync(async () =>
        {
            TForm latest = await form.ReadAsync();
            isChanged = form.IsChanged(latest);
            if (isChanged)
                form.Take(latest);
        }, shouldReload: false);
        StateHasChanged();
        return isChanged;
    }

    /// <summary>Waits until the reads under way have ended.</summary>
    protected async Task WhenReadAsync()
    {
        while (_inFlightLoad is { } reading)
            await reading;
    }

    /// <summary>Collects what the reads that the calling method makes from here on are answered with.</summary>
    protected CopyReading StartReading()
    {
        CopyReading? answered = _answered;
        _answered = null;
        _late = null;
        return _reading = CopyReading.Start(answered);
    }

    /// <summary>Has what Hasana answers replace the copies that <paramref name="reading" /> was answered with, if any: a late answer as it comes, else what it answers once the connection is back.</summary>
    protected void AwaitNewer(CopyReading reading)
    {
        reading.End();
        if (reading.CopiedAt is null)
            return;

        if (!reading.IsAnswerLate || reading != _reading)
        {
            AwaitConnection();
            return;
        }

        _late = reading;
        if (!_isAwaitingConnection)
            Connection.Changed += ReloadOnReturn;

        _isAwaitingConnection = true;
        _ = InvokeAsync(() => TakeLateAsync(reading));
    }

    /// <summary>Reads again once the connection is back; at once, but only one time, when it already is.</summary>
    protected void AwaitConnection()
    {
        if (_isAwaitingConnection)
            return;

        _isAwaitingConnection = true;
        Connection.Changed += ReloadOnReturn;
        if (Connection.IsOffline || _isReadAgainAtOnce)
            return;

        _isReadAgainAtOnce = true;
        StopAwaitingConnection();
        _ = InvokeAsync(ReloadSoonAsync);
    }

    /// <summary>Reads again what is shown, once there is a connection again or the organisation's day has changed.</summary>
    protected virtual Task ReadShownAgainAsync() => ReloadAsync();

    /// <summary>Forgets what the last change was refused for.</summary>
    protected void ForgetRefusal()
    {
        if (!_isLoadRefusal)
            Refused = null;
    }

    /// <summary>Gives up what is being read and forgets what the last read or change was refused for; the next source is read, the same one as before included.</summary>
    protected void StopReading()
    {
        _loadVersion++;
        CancelInFlightLoad();
        _readFor = null;
        Refused = null;
        _isLoadRefusal = false;
        IsMissing = false;
    }

    /// <summary>Keeps what a change or a further read was <paramref name="refused" /> with; for having no connection, until there is one again.</summary>
    private void Keep(RefusedException refused)
    {
        Refused = refused;
        if (_isDisposed)
            return;

        _connectionReturn ??= new ConnectionReturn(Connection, Clock, InvokeAsync, ForgetNoConnectionAsync);
        _connectionReturn.AwaitAfter(refused);
    }

    private Task ForgetNoConnectionAsync()
    {
        ForgetRefusal();
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>Reloads once <paramref name="change" /> has finished, unless a read has begun since the reload was asked for.</summary>
    private async Task ReloadIfOwedAfterAsync(Task change)
    {
        await change;
        if (_isReloadOwed)
            await ReloadAsync();
    }

    /// <summary>Waits for the renders asked for so far, then reads again unless a read began after the one numbered <paramref name="version" />.</summary>
    private async Task ReloadUnlessReadSinceAsync(long version)
    {
        await Task.Yield();
        if (_loadVersion == version)
            await RunReloadAsync();
    }

    private async Task RunAsideAsync(Func<Task> work)
    {
        try
        {
            await work();
            if (!_isDisposed)
                StateHasChanged();
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
        }
    }

    private Task ReadForNewSourceAsync()
    {
        if (LoadsFor is not { } source || source.Equals(_readFor))
            return Task.CompletedTask;

        _readFor = source;
        return RunFirstLoadAsync();
    }

    private async Task QueueReloadAfterInFlightAsync(long requestedVersion)
    {
        if (_inFlightLoad is { } running)
        {
            try
            {
                await running;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _pendingReload = null;
        if (_isDisposed || requestedVersion != _loadVersion)
            return;

        await RunReloadAsync();
    }

    private async Task RunReloadAsync()
    {
        await RunLoadAsync();
        if (!_isDisposed)
            StateHasChanged();
    }

    /// <summary>Reads what is not shown yet.</summary>
    private Task RunFirstLoadAsync() => RunLoadAsync(new RecentReading(Clock.GetTimestamp()) { CanShowOlder = ShouldShowRecent, AheadSince = ReadingAhead.FreshSince(Clock), WhenReady = _watchesOfParameters });

    private Task RunLoadAsync() => RunLoadAsync(new RecentReading(Clock.GetTimestamp()));

    /// <summary>Reads anew, taking what <paramref name="recent" /> allows from what was read lately when the component shows such.</summary>
    private async Task RunLoadAsync(RecentReading recent)
    {
        if (_isDisposed)
            return;

        _isReloadOwed = false;
        if (_answered is null)
            _shownRead = recent;

        long version = ++_loadVersion;
        CancelInFlightLoad();
        CancellationTokenSource cancellation = new();
        _loadCancellation = cancellation;

        Task load = ExecuteReadAsync(version, recent, cancellation.Token);
        _inFlightLoad = load;
        try
        {
            await load;
        }
        finally
        {
            if (_inFlightLoad == load)
                _inFlightLoad = null;

            if (_loadCancellation == cancellation)
                _loadCancellation = null;

            cancellation.Dispose();
        }
    }

    private async Task ExecuteReadAsync(long version, RecentReading recent, CancellationToken cancellationToken)
    {
        CopyReading reading = StartReading();
        reading.IsOverdue = recent.IsOverdue;
        RecentReading.Current = ShouldShowRecent ? recent : null;
        try
        {
            await ReadAsync(cancellationToken);
            recent.End();
            if (version != _loadVersion || _isDisposed)
                return;

            CopiedAt = reading.CopiedAt;
            AwaitNewer(reading);
            if (recent.IsRenewing)
                _ = InvokeAsync(() => ShowNewerAsync(version, recent));

            IsMissing = false;
            if (_isLoadRefusal)
            {
                Refused = null;
                _isLoadRefusal = false;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _isDisposed)
        {
            return;
        }
        catch (RefusedException refused) when (refused.Reason == Application.Refusals.Refusal.NoConnection)
        {
            reading.End();
            if (version == _loadVersion && !_isDisposed)
                AwaitConnection();
        }
        catch (RefusedException refused)
        {
            if (version != _loadVersion || _isDisposed)
                return;

            CopiedAt = null;
            IsMissing = true;
            Refused = refused;
            _isLoadRefusal = true;
        }

        _ = SyncWatchesAsync();
    }

    /// <summary>Once Hasana has answered what <paramref name="recent" /> showed from memory, reads again when it answered something else, unless something else read again before.</summary>
    private async Task ShowNewerAsync(long version, RecentReading recent)
    {
        if (!await recent.HasNewerAsync() || _isDisposed || version != _loadVersion)
            return;

        if (_actingFinished is not null)
        {
            await ReloadAsync();
            return;
        }

        await RunLoadAsync(recent.Again());
        if (!_isDisposed)
            StateHasChanged();
    }

    private void ReloadOnReturn(object? sender, EventArgs args)
    {
        if (Connection.IsOffline)
            return;

        _isReadAgainAtOnce = false;
        StopAwaitingConnection();
        CopyReading? late = _late;
        _late = null;
        _ = InvokeAsync(late is null ? ReadShownAgainAsync : () => ReloadWithAsync(late));
    }

    /// <summary>Reads again with the answers that <paramref name="late" /> has by now, asking anew for the others.</summary>
    private async Task ReloadWithAsync(CopyReading late)
    {
        await Task.Yield();
        if (_isDisposed || _reading != late)
            return;

        late.ForgetLate();
        _answered = late;
        await ReadShownAgainAsync();
    }

    /// <summary>
    ///     Reads again as soon as one of the late answers of <paramref name="reading" /> comes, unless something else read
    ///     again before. An answer that failed is asked for anew.
    /// </summary>
    private async Task TakeLateAsync(CopyReading reading)
    {
        await reading.WhenAnsweredAsync();
        if (_isDisposed || _late != reading)
            return;

        StopAwaitingConnection();
        _late = null;
        if (reading.HasLateFailure)
        {
            AwaitConnection();
            return;
        }

        _answered = reading;
        await ReadShownAgainAsync();
    }

    private void StopAwaitingConnection()
    {
        _isAwaitingConnection = false;
        Connection.Changed -= ReloadOnReturn;
    }

    /// <summary>Reads again after the read under way has ended.</summary>
    private async Task ReloadSoonAsync()
    {
        await Task.Yield();
        if (!_isDisposed)
            await ReadShownAgainAsync();
    }

    private void CancelInFlightLoad()
    {
        if (_loadCancellation is not { } cancellation)
            return;

        try
        {
            cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>Stops watching what the component no longer names and watches what it newly names, until the component may read.</summary>
    private async Task SyncWatchesAsync()
    {
        if (_isDisposed)
            return;

        Days.DayChanged -= ReadForNewDay;
        Days.DayChanged += ReadForNewDay;
        HashSet<LiveItem> atOnce = Watching.ToHashSet();
        HashSet<LiveItem> wanted = [.. atOnce, .. WatchingGathered];
        foreach (LiveItem item in _watches.Keys.Where(item => !wanted.Contains(item)).ToList())
        {
            _ = _watches[item].StopAsync();
            _watches.Remove(item);
        }

        List<Task> ready = new();
        foreach (LiveItem item in wanted.Where(item => !_watches.ContainsKey(item)).ToList())
        {
            StartedWatch watch = Feed.Start(new ReadItem(item, _shownRead?.WatchSince()), atOnce.Contains(item) ? OnLiveUpdateAsync : OnGatheredUpdateAsync);
            _watches[item] = watch.Watch;
            ready.Add(watch.Ready);
        }

        await Task.WhenAll(ready);
    }

    private Task OnLiveUpdateAsync() => InvokeAsync(ReloadAsync);

    private Task OnGatheredUpdateAsync() => InvokeAsync(GatherAsync);

    /// <summary>Reads again between <see cref="GATHERING" /> and <see cref="GATHERING_SPREAD" /> more after the first of the changes heard of meanwhile, unless a read has begun since the last of them.</summary>
    private async Task GatherAsync()
    {
        _gatheredAfter = _loadVersion;
        if (_isGathering)
            return;

        _isGathering = true;
        await Task.Delay(GATHERING + GATHERING_SPREAD * Random.Shared.NextDouble(), Clock);
        _isGathering = false;
        if (_gatheredAfter == _loadVersion)
            await ReloadAsync();
    }

    private void ReadForNewDay(object? sender, EventArgs args)
    {
        if (IsReadOnNewDay)
            _ = InvokeAsync(ReadShownAgainAsync);
    }
}
