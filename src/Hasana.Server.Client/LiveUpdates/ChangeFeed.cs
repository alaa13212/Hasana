using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates of one browser.</summary>
/// <param name="hubUrl">The hub's address, which <paramref name="logger" /> names when the hub cannot be reached.</param>
/// <param name="connect">Builds the connection to the hub.</param>
public sealed class ChangeFeed(Uri hubUrl, Func<HubConnection> connect, ILogger<ChangeFeed> logger) : IChangeFeed, IAsyncDisposable
{
    private readonly Dictionary<LiveItem, List<Func<Task>>> _watchers = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HubConnection? _connection;

    public async Task<IAsyncDisposable> WatchAsync(LiveItem item, Func<Task> onChanged)
    {
        await _gate.WaitAsync();
        try
        {
            bool isNew = Add(item, onChanged);
            bool isStarted = await EnsureStartedAsync();
            if (isNew && !isStarted)
                await TryInvokeAsync(LiveUpdateMessages.WATCH, item);
        }
        finally
        {
            _gate.Release();
        }

        return new Watch(this, item, onChanged);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not { } connection)
            return;

        connection.Reconnected -= RefreshAsync;
        await connection.DisposeAsync();
    }

    /// <summary>Stops running <paramref name="onChanged" /> for <paramref name="item" />, and stops the hub sending its updates once nobody here watches it.</summary>
    internal async Task StopAsync(LiveItem item, Func<Task> onChanged)
    {
        await _gate.WaitAsync();
        try
        {
            if (Remove(item, onChanged))
                await TryInvokeAsync(LiveUpdateMessages.UNWATCH, item);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Opens the connection when it is not open and asks the hub for every watched item; true when it did.</summary>
    private async Task<bool> EnsureStartedAsync()
    {
        if (_connection is null)
        {
            _connection = connect();
            _connection.On<LiveItem>(LiveUpdateMessages.CHANGED, ChangedAsync);
            _connection.Reconnected += RefreshAsync;
        }

        if (_connection.State != HubConnectionState.Disconnected)
            return false;

        if (!await TryStartAsync(_connection))
            return false;

        await WatchAllAsync();
        return true;
    }

    private async Task ChangedAsync(LiveItem item) => await RunAsync(CallbacksOf(item), item);

    /// <summary>Watches every item again and runs every callback after the connection returned.</summary>
    private async Task RefreshAsync(string? connectionId)
    {
        await WatchAllAsync();
        await RunAsync(AllCallbacks(), item: null);
    }

    private async Task WatchAllAsync()
    {
        foreach (LiveItem item in WatchedItems())
            await TryInvokeAsync(LiveUpdateMessages.WATCH, item);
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

    private async Task RunAsync(List<Func<Task>> callbacks, LiveItem? item)
    {
        foreach (Func<Task> callback in callbacks)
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
    }

    /// <summary>Starts the connection; false when the hub cannot be reached.</summary>
    private async Task<bool> TryStartAsync(HubConnection connection)
    {
        try
        {
            await connection.StartAsync();
            return true;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Live updates: the hub at {HubUrl} could not be reached, so this page will not update until it is reloaded", hubUrl);
            return false;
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
        catch (HubException exception)
        {
            logger.LogWarning(exception, "Live updates: the hub refused {Method} for {Kind} {Id}", method, item.Kind, item.Id);
        }
    }

    private sealed class Watch(ChangeFeed feed, LiveItem item, Func<Task> onChanged) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await feed.StopAsync(item, onChanged);
    }
}
