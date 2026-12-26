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

    /// <summary>The wait before each attempt to return, the last one repeated.</summary>
    private static readonly TimeSpan[] RETURN_DELAYS =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)];

    private readonly Dictionary<LiveItem, List<Func<Task>>> _watchers = new();
    /// <summary>What the hub answers to being asked for each watched item.</summary>
    private readonly Dictionary<LiveItem, Task> _joins = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _disposal = new();
    private HubConnection? _connection;
    private long _openedAt;
    private int _attempts;
    private bool _isReturning;

    public async Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged)
    {
        Task joined;
        await _gate.WaitAsync();
        try
        {
            bool isNew = Add(item, onChanged);
            bool isAlreadyOpen = _connection?.State == HubConnectionState.Connected;
            if (isAlreadyOpen && isNew)
                _joins[item] = TryInvokeAsync(LiveUpdateMessages.WATCH, item);
            else if (!isAlreadyOpen && !_isReturning && await TryOpenAsync() == Opening.Failed)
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

    public async ValueTask DisposeAsync()
    {
        await _disposal.CancelAsync();
        if (_connection is not { } connection)
            return;

        connection.Closed -= ReturnAsync;
        await connection.DisposeAsync();
    }

    /// <summary>Stops running <paramref name="onChanged" /> for <paramref name="item" />, and stops the hub sending its updates once nobody here watches it.</summary>
    internal async Task StopAsync(LiveItem item, Func<Task> onChanged)
    {
        Task left = Task.CompletedTask;
        await _gate.WaitAsync();
        try
        {
            if (Remove(item, onChanged))
            {
                _joins.Remove(item);
                left = TryInvokeAsync(LiveUpdateMessages.UNWATCH, item);
            }
        }
        finally
        {
            _gate.Release();
        }

        await left;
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
    private void Changed(LiveItem item) => _ = RunAsync(CallbacksOf(item), item);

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

        if (opening == Opening.Open)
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

    private async Task WatchAllAsync()
    {
        foreach (LiveItem item in WatchedItems())
            _joins[item] = TryInvokeAsync(LiveUpdateMessages.WATCH, item);

        await Task.WhenAll(_joins.Values);
    }

    /// <summary>Adds a callback for an item; true when nobody watched the item before.</summary>
    private bool Add(LiveItem item, Func<Task> onChanged)
    {
        lock (_watchers)
        {
            bool isNew = !_watchers.TryGetValue(item, out List<Func<Task>>? callbacks);
            if (isNew)
                _watchers[item] = callbacks = new List<Func<Task>>();

            callbacks!.Add(onChanged);
            return isNew;
        }
    }

    /// <summary>Removes a callback of an item; true when nobody watches the item any more.</summary>
    private bool Remove(LiveItem item, Func<Task> onChanged)
    {
        lock (_watchers)
        {
            if (!_watchers.TryGetValue(item, out List<Func<Task>>? callbacks) || !callbacks.Remove(onChanged) || callbacks.Count > 0)
                return false;

            _watchers.Remove(item);
            return true;
        }
    }

    private List<LiveItem> WatchedItems()
    {
        lock (_watchers)
            return _watchers.Keys.ToList();
    }

    private List<Func<Task>> CallbacksOf(LiveItem item)
    {
        lock (_watchers)
            return _watchers.GetValueOrDefault(item)?.ToList() ?? new List<Func<Task>>();
    }

    private List<Func<Task>> AllCallbacks()
    {
        lock (_watchers)
            return _watchers.Values.SelectMany(callbacks => callbacks).Distinct().ToList();
    }

    /// <summary>Runs <paramref name="callbacks" /> at the same time, for <paramref name="item" /> or, when null, for a connection that is back.</summary>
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
                logger.LogError(exception, "Live updates: a watcher failed to handle a reconnect refresh");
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

    private async Task TryInvokeAsync(string method, LiveItem item)
    {
        if (_connection is not { State: HubConnectionState.Connected } connection)
            return;

        try
        {
            await connection.InvokeAsync(method, item);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Live updates: {Method} for {Kind} {Id} failed", method, item.Kind, item.Id);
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
