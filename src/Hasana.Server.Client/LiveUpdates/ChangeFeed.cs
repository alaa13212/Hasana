using System.Net;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.Offline;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates of one browser over a connection to the hub at <paramref name="hubUrl" />.</summary>
/// <param name="connect">Builds the connection, one that does not return by itself.</param>
/// <param name="onSessionEnded">Runs when the hub refuses the connection because the session has ended.</param>
public sealed class ChangeFeed(Uri hubUrl, Func<HubConnection> connect, Action onSessionEnded, IConnection hasana, TimeProvider clock, ILogger<ChangeFeed> logger) : IChangeFeed, IAsyncDisposable
{
    /// <summary>How long a connection stays open before its next break counts as the first one.</summary>
    private static readonly TimeSpan STEADY = TimeSpan.FromMinutes(1);

    /// <summary>How long a component waits for the hub to take in a watch before it reads.</summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(1);

    /// <summary>The longest wait before each attempt to return, the last one repeated; each browser waits between half of it and all of it.</summary>
    private static readonly TimeSpan[] RETURN_DELAYS =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    /// <summary>How long after Hasana answers a call the next attempt to return is made at the latest, each browser at a moment of its own.</summary>
    private static readonly TimeSpan RETURN_SPREAD = TimeSpan.FromSeconds(2);

    /// <summary>How long after one attempt was made sooner another may be.</summary>
    private static readonly TimeSpan HURRY_EVERY = TimeSpan.FromSeconds(30);

    /// <summary>The wait before each attempt to ask again for the lists the hub failed to take in, the last one repeated.</summary>
    private static readonly TimeSpan[] RETRY_DELAYS = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    public event EventHandler? Heard;

    private readonly Dictionary<LiveItem, List<Func<Task>>> _watchers = new();
    /// <summary>The items that somebody began to watch, with when they were read, or that nobody watches any more, since the hub was last told.</summary>
    private readonly Dictionary<LiveItem, long?> _due = new();
    /// <summary>The items of the lists the hub failed to take in, with when they were read or, for those not read before, asked for.</summary>
    private readonly Dictionary<LiveItem, long?> _failed = new();
    /// <summary>What the hub answers to being asked for each watched item.</summary>
    private readonly Dictionary<LiveItem, Task> _joins = new();
    /// <summary>When a change of each watched item was last heard of.</summary>
    private readonly Dictionary<LiveItem, long> _heardAt = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _disposal = new();
    private HubConnection? _connection;
    private long _openedAt;
    private long? _returnedAt;

    /// <summary>Completes when Hasana answers a call after the last wait to return.</summary>
    private TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>When an attempt to return was last made sooner; null before the first.</summary>
    private long? _hurriedAt;

    private int _attempts;
    private bool _isReturning;
    private bool _isRetrying;

    public Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged) => WatchReadAsync(new ReadItem(item, null), onChanged);

    public StartedWatch Start(ReadItem read, Func<Task> onChanged)
    {
        if (_connection?.State != HubConnectionState.Connected)
            return new StartedWatch(WatchReadAsync(read with { ReadAt = read.ReadAt ?? clock.GetTimestamp() }, onChanged), Task.CompletedTask);

        Task<IAsyncDisposable> watch = WatchReadAsync(read, onChanged);
        return new StartedWatch(watch, read.ReadAt is null ? WaitForAsync(watch, read.Item) : Task.CompletedTask);
    }

    public async ValueTask DisposeAsync()
    {
        await _disposal.CancelAsync();
        if (_connection is not { } connection)
            return;

        connection.Closed -= ReturnAsync;
        await connection.DisposeAsync();
    }

    /// <summary>Stops running <paramref name="onChanged" /> for <paramref name="item" />, and asks the hub to stop sending its updates once nobody here watches it.</summary>
    internal async Task StopAsync(LiveItem item, Func<Task> onChanged)
    {
        if (!Remove(item, onChanged))
            return;

        await Task.Yield();
        await _gate.WaitAsync();
        try
        {
            if (_connection?.State == HubConnectionState.Connected)
                TellHub();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Splits <paramref name="items" /> into those that one message names together; those named alone come first, so that lists beyond <see cref="LiveUpdateMessages.MAX_WATCHED" /> do not crowd them out.</summary>
    private static IEnumerable<LiveItem[]> InMessages(List<LiveItem> items) =>
        items.Where(item => !item.IsWatchedInLists()).Select(item => new[] { item }).Concat(items.Where(item => item.IsWatchedInLists()).Chunk(LiveUpdateMessages.MAX_ITEMS));

    private async Task<IAsyncDisposable> WatchReadAsync(ReadItem read, Func<Task> onChanged)
    {
        LiveItem item = read.Item;
        if (Add(read, onChanged))
            _ = TryRunAsync(onChanged, item);

        await Task.Yield();
        Task joined;
        await _gate.WaitAsync();
        try
        {
            if (_connection?.State == HubConnectionState.Connected)
                TellHub();
            else if (!_isReturning && await TryOpenAsync() == Opening.Failed)
                _ = ReturnAsync(null);

            joined = _joins.GetValueOrDefault(item, Task.CompletedTask);
        }
        finally
        {
            _gate.Release();
        }

        await joined;
        return new Watch(this, item, onChanged);
    }

    /// <summary>Waits a short while for <paramref name="watch" />; once one that takes longer has begun, asks the hub whether <paramref name="item" /> changed meanwhile.</summary>
    private async Task WaitForAsync(Task watch, LiveItem item)
    {
        if (await Task.WhenAny(watch, Task.Delay(PATIENCE, clock, _disposal.Token)) != watch)
            _ = AskAfterAsync(watch, new ReadItem(item, clock.GetTimestamp()));
    }

    private async Task AskAfterAsync(Task watch, ReadItem read)
    {
        await watch;
        await RunChangedAsync([TryJoinAsync([read.Item], read.ReadAt)]);
    }

    /// <summary>Opens the connection when it is not open and asks the hub for every watched item.</summary>
    private async Task<Opening> TryOpenAsync()
    {
        if (_connection is null)
        {
            _connection = connect();
            _connection.On<LiveItem>(LiveUpdateMessages.CHANGED, Changed);
            _connection.Closed += ReturnAsync;
        }

        if (_connection.State != HubConnectionState.Disconnected)
            return Opening.Open;

        Opening opening = await TryStartAsync(_connection);
        if (opening == Opening.SessionEnded)
            onSessionEnded();

        if (opening != Opening.Open)
            return opening;

        _openedAt = clock.GetTimestamp();
        await WatchAllAsync();
        return Opening.Open;
    }

    /// <summary>Tells everyone watching <paramref name="item" />, without holding up the updates after it.</summary>
    private void Changed(LiveItem item)
    {
        Heard?.Invoke(this, EventArgs.Empty);
        _ = RunAsync(Hear(item), item);
    }

    /// <summary>
    ///     Opens the connection again after it broke, trying until it opens, the session has ended or nobody here watches anything,
    ///     and runs every callback once it is open.
    /// </summary>
    private async Task ReturnAsync(Exception? reason)
    {
        if (reason is not null)
            logger.LogWarning(reason, "Live updates: the connection to the hub at {HubUrl} broke", hubUrl);

        if (!await BeginReturningAsync())
            return;

        Opening opening = Opening.Failed;
        _answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hasana.Answered += NoteAnswer;
        while (opening == Opening.Failed)
        {
            await WaitToReturnAsync(RETURN_DELAYS[Math.Min(_attempts, RETURN_DELAYS.Length - 1)]);
            _attempts++;
            opening = await TryReturnAsync();
        }

        hasana.Answered -= NoteAnswer;

        if (opening != Opening.Open)
            return;

        _returnedAt = clock.GetTimestamp();
        Heard?.Invoke(this, EventArgs.Empty);
        await RunAsync(AllCallbacks(), item: null);
    }

    private void NoteAnswer(object? sender, EventArgs args) => _answered.TrySetResult();

    /// <summary>Waits for at most <paramref name="longest" />, and for at most <see cref="RETURN_SPREAD" /> once Hasana answers a call and <see cref="HURRY_EVERY" /> has passed since that last shortened a wait.</summary>
    private async Task WaitToReturnAsync(TimeSpan longest)
    {
        using CancellationTokenSource answered = CancellationTokenSource.CreateLinkedTokenSource(_disposal.Token);
        Task waited = DelayAsync(longest * (1 - Random.Shared.NextDouble() / 2), answered.Token);
        TimeSpan hurriedAgo = _hurriedAt is { } hurriedAt ? clock.GetElapsedTime(hurriedAt) : HURRY_EVERY;
        if (hurriedAgo < HURRY_EVERY)
            await Task.WhenAny(waited, DelayAsync(HURRY_EVERY - hurriedAgo, answered.Token));

        if (await Task.WhenAny(waited, _answered.Task) != waited)
        {
            _hurriedAt = clock.GetTimestamp();
            await Task.WhenAny(waited, DelayAsync(RETURN_SPREAD * Random.Shared.NextDouble(), answered.Token));
            await answered.CancelAsync();
        }

        await waited;
        _answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Waits for <paramref name="time" />, or until <paramref name="cancellationToken" /> is canceled.</summary>
    private async Task DelayAsync(TimeSpan time, CancellationToken cancellationToken) =>
        await Task.Delay(time, clock, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);

    /// <summary>Marks the feed as returning; false when it is already.</summary>
    private async Task<bool> BeginReturningAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_isReturning)
                return false;

            if (clock.GetElapsedTime(_openedAt) >= STEADY)
                _attempts = 0;

            _isReturning = true;
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Makes one attempt to return; the feed is no longer returning unless it failed.</summary>
    private async Task<Opening> TryReturnAsync()
    {
        await _gate.WaitAsync();
        try
        {
            Opening opening = _disposal.IsCancellationRequested || WatchedItems().Count == 0 ? Opening.NotNeeded : await TryOpenAsync();
            _isReturning = opening == Opening.Failed;
            return opening;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Asks the hub of a connection just opened for every watched item.</summary>
    private async Task WatchAllAsync()
    {
        MakeFailedDue();
        Dictionary<LiveItem, long?> readAt = TakeDue().Joining.ToDictionary(read => read.Item, read => read.ReadAt);
        _joins.Clear();
        Join(WatchedItems().Select(item => new ReadItem(item, readAt.GetValueOrDefault(item))).ToList());
        await Task.WhenAll(_joins.Values);
    }

    /// <summary>Asks the hub to leave the items that nobody watches any more, which makes room, and then for those that somebody began to watch since it was last told.</summary>
    private void TellHub()
    {
        (List<ReadItem> joining, List<LiveItem> leaving) = TakeDue();
        foreach (LiveItem item in leaving)
            _joins.Remove(item);

        foreach (LiveItem[] together in InMessages(leaving))
            _ = TryLeaveAsync(together);

        Join(joining);
    }

    /// <summary>Asks the hub again for what it failed to take in, ever less often, until it takes it in, nobody watches it any more or the connection breaks.</summary>
    private async Task RetryAsync()
    {
        for (int attempt = 0; _failed.Count > 0; attempt++)
        {
            await Task.Delay(RETRY_DELAYS[Math.Min(attempt, RETRY_DELAYS.Length - 1)], clock, _disposal.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (_disposal.IsCancellationRequested || _connection?.State != HubConnectionState.Connected)
                break;

            await RetryOnceAsync();
        }

        _isRetrying = false;
    }

    /// <summary>Asks the hub once for what it failed to take in and waits for its answers.</summary>
    private async Task RetryOnceAsync()
    {
        Task[] answers;
        await _gate.WaitAsync();
        try
        {
            if (_connection?.State != HubConnectionState.Connected)
                return;

            MakeFailedDue();
            TellHub();
            answers = _joins.Values.Distinct().ToArray();
        }
        finally
        {
            _gate.Release();
        }

        await Task.WhenAll(answers);
    }

    private void Join(List<ReadItem> reads)
    {
        Dictionary<LiveItem, long?> readAt = reads.ToDictionary(read => read.Item, read => read.ReadAt);
        List<Task<IReadOnlyList<LiveItem>>> answers = new();
        foreach (LiveItem[] together in InMessages(readAt.Keys.ToList()))
        {
            Task<IReadOnlyList<LiveItem>> joined = TryJoinAsync(together, together.Min(item => readAt[item]));
            foreach (LiveItem item in together)
                _joins[item] = joined;

            answers.Add(joined);
        }

        _ = RunChangedAsync(answers);
    }

    /// <summary>Runs the callbacks of the items that may have changed since they were read, each once however many of <paramref name="answers" /> name its items.</summary>
    private async Task RunChangedAsync(List<Task<IReadOnlyList<LiveItem>>> answers)
    {
        IReadOnlyList<LiveItem>[] changed = await Task.WhenAll(answers);
        await RunAsync(changed.SelectMany(items => items).SelectMany(Hear).Distinct().ToList(), item: null);
    }

    /// <summary>Has the hub told again of what it failed to take in and somebody still watches.</summary>
    private void MakeFailedDue()
    {
        lock (_watchers)
        {
            foreach ((LiveItem item, long? readAt) in _failed.Where(failed => _watchers.ContainsKey(failed.Key)))
                _due[item] = Earlier(readAt, _due.GetValueOrDefault(item));

            _failed.Clear();
        }
    }

    /// <summary>Keeps <paramref name="reads" />, which the hub failed to take in, to ask for them again later.</summary>
    private void KeepFailed(IEnumerable<ReadItem> reads)
    {
        lock (_watchers)
        {
            foreach (ReadItem read in reads)
                _failed[read.Item] = Earlier(read.ReadAt, _failed.GetValueOrDefault(read.Item));
        }

        if (_isRetrying)
            return;

        _isRetrying = true;
        _ = RetryAsync();
    }

    /// <summary>The earlier of two timestamps, either of which may be missing.</summary>
    private static long? Earlier(long? one, long? other) => one is { } first && other is { } second ? Math.Min(first, second) : one ?? other;

    /// <summary>Takes what the hub is still to be told: the items watched now and those that are not.</summary>
    private (List<ReadItem> Joining, List<LiveItem> Leaving) TakeDue()
    {
        lock (_watchers)
        {
            ILookup<bool, ReadItem> due = _due.ToLookup(item => _watchers.ContainsKey(item.Key), item => new ReadItem(item.Key, item.Value));
            _due.Clear();
            return (due[true].ToList(), due[false].Select(read => read.Item).ToList());
        }
    }

    /// <summary>
    ///     Adds a callback for an item, which the hub is to be told of when nobody watched the item before; whether others who watch it
    ///     heard of a change since it was read.
    /// </summary>
    private bool Add(ReadItem read, Func<Task> onChanged)
    {
        lock (_watchers)
        {
            if (!_watchers.TryGetValue(read.Item, out List<Func<Task>>? callbacks))
            {
                _watchers[read.Item] = callbacks = new List<Func<Task>>();
                _due[read.Item] = read.ReadAt;
            }
            else if (_due.TryGetValue(read.Item, out long? readAt))
                _due[read.Item] = Earlier(readAt, read.ReadAt);

            callbacks.Add(onChanged);
            return callbacks.Count > 1 && read.ReadAt is { } began && (_heardAt.GetValueOrDefault(read.Item, long.MinValue) >= began || _returnedAt >= began);
        }
    }

    /// <summary>Removes a callback of an item; true when nobody watches the item any more, which the hub is to be told of.</summary>
    private bool Remove(LiveItem item, Func<Task> onChanged)
    {
        lock (_watchers)
        {
            if (!_watchers.TryGetValue(item, out List<Func<Task>>? callbacks) || !callbacks.Remove(onChanged) || callbacks.Count > 0)
                return false;

            _watchers.Remove(item);
            _heardAt.Remove(item);
            _due[item] = null;
            return true;
        }
    }

    private List<LiveItem> WatchedItems()
    {
        lock (_watchers)
            return _watchers.Keys.ToList();
    }

    /// <summary>Notes that <paramref name="item" /> changed; the callbacks of everyone watching it.</summary>
    private List<Func<Task>> Hear(LiveItem item)
    {
        lock (_watchers)
        {
            if (!_watchers.TryGetValue(item, out List<Func<Task>>? callbacks))
                return new List<Func<Task>>();

            _heardAt[item] = clock.GetTimestamp();
            return callbacks.ToList();
        }
    }

    private List<Func<Task>> AllCallbacks()
    {
        lock (_watchers)
            return _watchers.Values.SelectMany(callbacks => callbacks).Distinct().ToList();
    }

    /// <summary>Runs <paramref name="callbacks" /> at the same time, for <paramref name="item" /> or, when null, for several items or a connection that is back.</summary>
    private Task RunAsync(List<Func<Task>> callbacks, LiveItem? item) => Task.WhenAll(callbacks.Select(callback => TryRunAsync(callback, item)));

    private async Task TryRunAsync(Func<Task> callback, LiveItem? item)
    {
        try
        {
            await callback();
        }
        catch (Exception exception)
        {
            if (item is { } changed)
                logger.LogError(exception, "Live updates: a watcher failed to handle an update for {Kind} {Id}", changed.Kind, changed.Id);
            else
                logger.LogError(exception, "Live updates: a watcher failed to read again after the connection returned or the watch began");
        }
    }

    private async Task<Opening> TryStartAsync(HubConnection connection)
    {
        try
        {
            await connection.StartAsync(_disposal.Token);
            return Opening.Open;
        }
        catch (HttpRequestException refused) when (refused.StatusCode == HttpStatusCode.Unauthorized)
        {
            logger.LogInformation("Live updates: the hub at {HubUrl} refused the connection, as the session has ended", hubUrl);
            return Opening.SessionEnded;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Live updates: attempt {Attempt} to connect to the hub at {HubUrl} failed, so this page does not update until a later one succeeds", _attempts, hubUrl);
            return Opening.Failed;
        }
    }

    /// <summary>Asks the hub for <paramref name="items" />, the earliest of them read at <paramref name="readAt" />; those that may have changed since. A list it fails to take in is asked for again later.</summary>
    private async Task<IReadOnlyList<LiveItem>> TryJoinAsync(LiveItem[] items, long? readAt)
    {
        long askedAt = clock.GetTimestamp();
        WatchList list = new(items, readAt is { } began ? clock.GetElapsedTime(began) : null);
        bool isList = items[0].IsWatchedInLists();
        IReadOnlyList<LiveItem> changed = [];
        bool isTold = await TryTellAsync(items, async connection => changed = isList ? await JoinListAsync(connection, list) : await JoinOneAsync(connection, list));
        if (isList && !isTold && _connection?.State == HubConnectionState.Connected)
            KeepFailed(items.Select(item => new ReadItem(item, readAt ?? askedAt)));

        return changed;
    }

    /// <summary>Asks the hub for the one item of <paramref name="list" />, of a kind that it takes in no list; the item when it may have changed since it was read.</summary>
    private static async Task<IReadOnlyList<LiveItem>> JoinOneAsync(HubConnection connection, WatchList list)
    {
        LiveItem item = list.Items[0];
        if (list.ReadAgo is { } readAgo)
            return await connection.InvokeAsync<bool>(LiveUpdateMessages.WATCH_READ, item, readAgo) ? list.Items : [];

        await connection.InvokeAsync(LiveUpdateMessages.WATCH, item);
        return [];
    }

    /// <summary>Asks the hub for the items of <paramref name="list" />; those that may have changed since they were read.</summary>
    private async Task<IReadOnlyList<LiveItem>> JoinListAsync(HubConnection connection, WatchList list)
    {
        WatchAnswer answer = await connection.InvokeAsync<WatchAnswer>(LiveUpdateMessages.WATCH_ALL, list);
        if (answer.Refused is [{ } refused, ..])
            logger.LogWarning("Live updates: the hub refused {Count} of {Asked} items, the first being {Kind} {Id}", answer.Refused.Count, list.Items.Count, refused.Kind, refused.Id);

        return answer.Changed;
    }

    private Task TryLeaveAsync(LiveItem[] items) => TryTellAsync(items, connection =>
        items is [{ } only] ? connection.InvokeAsync(LiveUpdateMessages.UNWATCH, only) : connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, items));

    /// <summary>Tells the hub of <paramref name="items" /> with <paramref name="tell" />; false when it failed or the connection is not open.</summary>
    private async Task<bool> TryTellAsync(IReadOnlyList<LiveItem> items, Func<HubConnection, Task> tell)
    {
        if (_connection is not { State: HubConnectionState.Connected } connection)
            return false;

        try
        {
            await tell(connection);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Live updates: telling the hub to watch or leave {Count} items failed, the first being {Kind} {Id}", items.Count, items[0].Kind, items[0].Id);
            return false;
        }
    }

    /// <summary>How an attempt to open the connection ended.</summary>
    private enum Opening
    {
        Open,
        Failed,
        SessionEnded,
        NotNeeded,
    }

    private sealed class Watch(ChangeFeed feed, LiveItem item, Func<Task> onChanged) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await feed.StopAsync(item, onChanged);
    }
}
