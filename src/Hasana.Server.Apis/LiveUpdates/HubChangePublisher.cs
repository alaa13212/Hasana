using Hasana.Application.LiveUpdates;
using Microsoft.AspNetCore.SignalR;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>Sends each changed item to the connections watching it, on this container and, with Redis set, on every other; the workspace's lists come after the items they list.</summary>
internal sealed class HubChangePublisher(IHubContext<ChangesHub> hub, IRecentChanges recent) : IChangePublisher
{
    public async Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken)
    {
        recent.Remember(items);
        foreach (LiveItem item in items.OrderBy(item => item.IsWorkspaceList()))
            await hub.Clients.Group(item.ToGroupName()).SendAsync(LiveUpdateMessages.CHANGED, item, cancellationToken);
    }
}
