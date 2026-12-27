using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>The items that the connection <paramref name="connectionId" /> watches, at most <see cref="LiveUpdateMessages.MAX_WATCHED" />, each counted once.</summary>
internal sealed class ConnectionWatches(string connectionId)
{
    private readonly HashSet<LiveItem> _items = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Has the connection join the groups of <paramref name="items" /> in their order until it watches the most it may; those it now watches.</summary>
    public async Task<IReadOnlySet<LiveItem>> JoinAsync(IGroupManager groups, IEnumerable<LiveItem> items)
    {
        await _gate.WaitAsync();
        try
        {
            HashSet<LiveItem> joined = items.Where(TryCount).ToHashSet();
            await Task.WhenAll(joined.Select(item => groups.AddToGroupAsync(connectionId, item.ToGroupName())));
            return joined;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Has the connection leave the groups of those of <paramref name="items" /> that it watches.</summary>
    public async Task LeaveAsync(IGroupManager groups, IEnumerable<LiveItem> items)
    {
        await _gate.WaitAsync();
        try
        {
            HashSet<LiveItem> left = items.Where(_items.Contains).ToHashSet();
            await Task.WhenAll(left.Select(item => groups.RemoveFromGroupAsync(connectionId, item.ToGroupName())));
            _items.ExceptWith(left);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Counts <paramref name="item" /> among the watched; false when it is not among them and there is no room for it.</summary>
    private bool TryCount(LiveItem item)
    {
        if (_items.Contains(item))
            return true;

        return _items.Count < LiveUpdateMessages.MAX_WATCHED && _items.Add(item);
    }
}
