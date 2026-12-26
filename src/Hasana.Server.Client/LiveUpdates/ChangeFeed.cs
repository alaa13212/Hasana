using System.Net;
using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates of one browser over a connection to the hub at <paramref name="hubUrl" />.</summary>
/// <param name="connect">Builds the connection, one that does not return by itself.</param>
/// <param name="onSessionEnded">Runs when the hub refuses the connection because the session has ended.</param>
public sealed class ChangeFeed(Uri hubUrl, Func<HubConnection> connect, Action onSessionEnded, TimeProvider clock, ILogger<ChangeFeed> logger) : IChangeFeed, IAsyncDisposable
{
    /// <summary>How long a connection stays open before its next break counts as the first one.</summary>
    private static readonly TimeSpan STEADY = TimeSpan.FromMinutes(1);

    /// <summary>How long a component waits for the hub to take in a watch before it reads.</summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(1);

    /// <summary>The wait before each attempt to return, the last one repeated.</summary>
    private static readonly TimeSpan[] RETURN_DELAYS =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    private readonly Dictionary<LiveItem, List<Func<Task>>> _watchers = new();
    /// <summary>The items that somebody began to watch, with when they were read, or that nobody watches any more, since the hub was last told.</summary>
    private readonly Dictionary<LiveItem, long?> _due = new();
    /// <summary>What the hub answers to being asked for each watched item.</summary>
    private readonly Dictionary<LiveItem, Task> _joins = new();
    /// <summary>When a change of each watched item was last heard of.</summary>
    private readonly Dictionary<LiveItem, long> _heardAt = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _disposal = new();
    private HubConnection? _connection;
    private long _openedAt;
    private long? _returnedAt;
    private int _attempts;
    private bool _isReturning;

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

    /// <summary>Splits <paramref name="items" /> into those that one message names together.</summary>
    private static IEnumerable<LiveItem[]> InMessages(List<LiveItem> items) =>
        items.Where(item => item.IsWatchedInLists()).Chunk(LiveUpdateMessages.MAX_ITEMS).Concat(items.Where(item => !item.IsWatchedInLists()).Select(item => new[] { item }));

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
        await TryJoinAsync(new WatchList([read.Item], clock.GetElapsedTime(read.ReadAt!.Value)));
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
    private void Changed(LiveItem item) => _ = RunAsync(Hear(item), item);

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
        while (opening == Opening.Failed)
        {
            await Task.Delay(RETURN_DELAYS[Math.Min(_attempts, RETURN_DELAYS.Length - 1)], clock, _disposal.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            _attempts++;
            opening = await TryReturnAsync();
        }

        if (opening != Opening.Open)
            return;

        _returnedAt = clock.GetTimestamp();
        await RunAsync(AllCallbacks(), item: null);
    }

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
        Dictionary<LiveItem, long?> readAt = TakeDue().Joining.ToDictionary(read => read.Item, read => read.ReadAt);
        _joins.Clear();
        Join(WatchedItems().Select(item => new ReadItem(item, readAt.GetValueOrDefault(item))).ToList());
        await Task.WhenAll(_joins.Values);
    }

    /// <summary>Asks the hub for the items that somebody began to watch since it was last told, and to leave those that nobody watches any more.</summary>
    private void TellHub()
    {
        (List<ReadItem> joining, List<LiveItem> leaving) = TakeDue();
        Join(joining);
        foreach (LiveItem item in leaving)
            _joins.Remove(item);

        foreach (LiveItem[] together in InMessages(leaving))
            _ = TryLeaveAsync(together);
    }

    private void Join(List<ReadItem> reads)
    {
        Dictionary<LiveItem, long?> readAt = reads.ToDictionary(read => read.Item, read => read.ReadAt);
        foreach (LiveItem[] together in InMessages(readAt.Keys.ToList()))
        {
            Task joined = TryJoinAsync(new WatchList(together, together.Min(item => readAt[item]) is { } began ? clock.GetElapsedTime(began) : null));
            foreach (LiveItem item in together)
                _joins[item] = joined;
        }
    }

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
            {
                _due[read.Item] = readAt is { } earlier && read.ReadAt is { } later ? Math.Min(earlier, later) : readAt ?? read.ReadAt;
            }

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

    private Task TryJoinAsync(WatchList list) => TryTellAsync(list.Items, async connection =>
    {
        if (list.Items is [{ } only])
        {
            if (list.ReadAgo is not { } readAgo)
                await connection.InvokeAsync(LiveUpdateMessages.WATCH, only);
            else if (await connection.InvokeAsync<bool>(LiveUpdateMessages.WATCH_READ, only, readAgo))
                _ = RunAsync(Hear(only), only);

            return;
        }

        WatchAnswer answer = await connection.InvokeAsync<WatchAnswer>(LiveUpdateMessages.WATCH_ALL, list);
        if (answer.Refused is [{ } refused, ..])
            logger.LogWarning("Live updates: the hub refused {Count} of {Asked} items, the first being {Kind} {Id}", answer.Refused.Count, list.Items.Count, refused.Kind, refused.Id);

        _ = RunAsync(answer.Changed.SelectMany(Hear).Distinct().ToList(), item: null);
    });

    private Task TryLeaveAsync(LiveItem[] items) => TryTellAsync(items, connection =>
        items is [{ } only] ? connection.InvokeAsync(LiveUpdateMessages.UNWATCH, only) : connection.InvokeAsync(LiveUpdateMessages.UNWATCH_ALL, items));

    private async Task TryTellAsync(IReadOnlyList<LiveItem> items, Func<HubConnection, Task> tell)
    {
        if (_connection is not { State: HubConnectionState.Connected } connection)
            return;

        try
        {
            await tell(connection);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Live updates: telling the hub to watch or leave {Count} items failed, the first being {Kind} {Id}", items.Count, items[0].Kind, items[0].Id);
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
