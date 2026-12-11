using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>The live updates of one browser, over a single SignalR connection that opens when the first item is watched.</summary>
/// <param name="connect">Builds the connection to the live updates hub.</param>
public sealed class ChangeFeed(Func<HubConnection> connect) : IChangeFeed, IAsyncDisposable
{
    private readonly Dictionary<ChangedItem, List<Func<Task>>> _watchers = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HubConnection? _connection;

    public async Task<IAsyncDisposable> WatchAsync(ChangedItem item, Func<Task> onChanged)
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
    internal async Task StopAsync(ChangedItem item, Func<Task> onChanged)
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
            _connection.On<ChangedItem>(LiveUpdateMessages.CHANGED, ChangedAsync);
            _connection.Reconnected += RefreshAsync;
        }

        if (_connection.State != HubConnectionState.Disconnected)
            return false;

        if (!await TryStartAsync(_connection))
            return false;

        await WatchAllAsync();
        return true;
    }

    private async Task ChangedAsync(ChangedItem item) => await RunAsync(CallbacksOf(item));

    /// <summary>Asks the hub for every watched item again after the connection returned, and runs every callback because updates may have been missed.</summary>
    private async Task RefreshAsync(string? connectionId)
    {
        await WatchAllAsync();
        await RunAsync(AllCallbacks());
    }

    private async Task WatchAllAsync()
    {
        foreach (ChangedItem item in WatchedItems())
            await TryInvokeAsync(LiveUpdateMessages.WATCH, item);
    }

    /// <summary>Adds a callback for an item; true when nobody watched the item before.</summary>
    private bool Add(ChangedItem item, Func<Task> onChanged)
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
    private bool Remove(ChangedItem item, Func<Task> onChanged)
    {
        lock (_watchers)
        {
            if (!_watchers.TryGetValue(item, out List<Func<Task>>? callbacks) || !callbacks.Remove(onChanged) || callbacks.Count > 0)
                return false;

            _watchers.Remove(item);
            return true;
        }
    }

    private List<ChangedItem> WatchedItems()
    {
        lock (_watchers)
            return _watchers.Keys.ToList();
    }

    private List<Func<Task>> CallbacksOf(ChangedItem item)
    {
        lock (_watchers)
            return _watchers.GetValueOrDefault(item)?.ToList() ?? new List<Func<Task>>();
    }

    private List<Func<Task>> AllCallbacks()
    {
        lock (_watchers)
            return _watchers.Values.SelectMany(callbacks => callbacks).Distinct().ToList();
    }

    private static async Task RunAsync(List<Func<Task>> callbacks)
    {
        foreach (Func<Task> callback in callbacks)
            await callback();
    }

    /// <summary>Starts the connection; false when the hub cannot be reached, which leaves the page without live updates.</summary>
    private static async Task<bool> TryStartAsync(HubConnection connection)
    {
        try
        {
            await connection.StartAsync();
            return true;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private async Task TryInvokeAsync(string method, ChangedItem item)
    {
        if (_connection is not { State: HubConnectionState.Connected } connection)
            return;

        try
        {
            await connection.InvokeAsync(method, item);
        }
        catch (HubException)
        {
        }
    }

    private sealed class Watch(ChangeFeed feed, ChangedItem item, Func<Task> onChanged) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await feed.StopAsync(item, onChanged);
    }
}
