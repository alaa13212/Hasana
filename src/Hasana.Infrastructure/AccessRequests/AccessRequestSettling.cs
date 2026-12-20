using Hasana.Application.LiveUpdates;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class AccessRequestSettling(HasanaDbContext db, IVisibility visibility, ILiveReach reach, TimeProvider clock) : IAccessRequestSettling
{
    public async Task SettleAsync(long recipientId, CancellationToken cancellationToken)
    {
        List<AccessRequest> open = await db.AccessRequests.AsNoTracking()
            .Where(request => request.State == AccessRequestState.Open && db.InboxItems.Any(item => item.AccessRequestId == request.Id && item.RecipientId == recipientId))
            .ToListAsync(cancellationToken);
        List<long> needless = new();
        foreach (IGrouping<long, AccessRequest> asked in open.GroupBy(request => request.RequesterId))
        {
            ReadScope scope = await visibility.GetScopeOfAsync(asked.Key, cancellationToken);
            foreach (AccessRequest request in asked)
            {
                if (await MayReadAsync(scope, request.Item, cancellationToken))
                    needless.Add(request.Id);
            }
        }

        if (needless.Count > 0)
            await CloseAsync(needless, cancellationToken);
    }

    public Task<bool> MayReadAsync(ReadScope scope, AccessItem item, CancellationToken cancellationToken) => item.Kind == AccessItemKind.Project
        ? db.Projects.Where(scope.Projects).AnyAsync(project => project.Id == item.Id, cancellationToken)
        : db.Portfolios.Where(scope.Portfolios).AnyAsync(portfolio => portfolio.Id == item.Id, cancellationToken);

    /// <summary>Closes the open requests with <paramref name="requestIds" /> as no longer needed and marks what told of them seen.</summary>
    private Task CloseAsync(List<long> requestIds, CancellationToken cancellationToken) =>
        db.ChangeTogetherAsync(async () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            await db.AccessRequests.Where(request => requestIds.Contains(request.Id) && request.State == AccessRequestState.Open)
                .ExecuteUpdateAsync(set => set.SetProperty(request => request.State, AccessRequestState.NoLongerNeeded).SetProperty(request => request.ClosedAt, now), cancellationToken);
            IQueryable<InboxItem> unseen = db.InboxItems.Where(item => item.AccessRequestId != null && requestIds.Contains(item.AccessRequestId.Value) && item.SeenAt == null);
            List<long> told = await unseen.Select(item => item.RecipientId).Distinct().ToListAsync(cancellationToken);
            await unseen.ExecuteUpdateAsync(set => set.SetProperty(item => item.SeenAt, now), cancellationToken);
            reach.Record(db, told.Select(personId => new LiveItem(LiveItemKind.Inbox, personId)));
        });
}
