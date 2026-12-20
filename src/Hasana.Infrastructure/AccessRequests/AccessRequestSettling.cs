using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class AccessRequestSettling(HasanaDbContext db, IVisibility visibility, TimeProvider clock) : IAccessRequestSettling
{
    public async Task SettleItemAsync(AccessItem item, CancellationToken cancellationToken) =>
        await CloseAsync(await Open().Where(AccessRequest.AskingFor(item)).ToListAsync(cancellationToken), cancellationToken);

    public async Task SettleMemberAsync(long personId, AccessItem item, CancellationToken cancellationToken) =>
        await CloseAsync(await Open().Where(request => request.RequesterId == personId).Where(AccessRequest.AskingFor(item)).ToListAsync(cancellationToken), cancellationToken);

    public async Task SettleRequestersAsync(IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = await Open().Where(request => personIds.Contains(request.RequesterId)).ToListAsync(cancellationToken);
        List<AccessRequest> needless = new();
        foreach (IGrouping<long, AccessRequest> asked in open.GroupBy(request => request.RequesterId))
        {
            ReadScope scope = await visibility.GetScopeOfAsync(asked.Key, cancellationToken);
            IReadOnlySet<AccessItem> readable = await visibility.ReadableAmongAsync(scope, asked.Select(request => request.Item).ToList(), cancellationToken);
            needless.AddRange(asked.Where(request => readable.Contains(request.Item)));
        }

        await CloseAsync(needless, cancellationToken);
    }

    private IQueryable<AccessRequest> Open() => db.AccessRequests.Where(request => request.State == AccessRequestState.Open);

    /// <summary>Closes those of <paramref name="requests" /> still open as no longer needed and marks what told of them seen.</summary>
    private async Task CloseAsync(List<AccessRequest> requests, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = requests.Where(request => request.IsOpen).ToList();
        if (open.Count == 0)
            return;

        DateTimeOffset now = clock.GetUtcNow();
        long[] requestIds = open.Select(request => request.Id).ToArray();
        foreach (AccessRequest request in open)
            request.CloseAsNoLongerNeeded(now);

        foreach (InboxItem told in await db.InboxItems.Where(item => item.AccessRequestId != null && requestIds.Contains(item.AccessRequestId.Value) && item.SeenAt == null)
                     .ToListAsync(cancellationToken))
            told.MarkSeen(now);
    }
}
