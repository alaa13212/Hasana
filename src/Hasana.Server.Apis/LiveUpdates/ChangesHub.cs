using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>The hub a signed-in browser joins to hear that items it shows changed; it names the item and nothing more.</summary>
internal sealed class ChangesHub : Hub
{
    /// <summary>Starts sending this connection a message whenever <paramref name="item" /> changes.</summary>
    [HubMethodName(LiveUpdateMessages.WATCH)]
    public Task WatchAsync(ChangedItem item) => Groups.AddToGroupAsync(Context.ConnectionId, item.ToGroupName());

    /// <summary>Stops sending this connection messages about <paramref name="item" />.</summary>
    [HubMethodName(LiveUpdateMessages.UNWATCH)]
    public Task UnwatchAsync(ChangedItem item) => Groups.RemoveFromGroupAsync(Context.ConnectionId, item.ToGroupName());
}
