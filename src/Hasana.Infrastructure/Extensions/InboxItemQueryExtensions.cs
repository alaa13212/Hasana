using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Queries of Inbox items.</summary>
internal static class InboxItemQueryExtensions
{
    /// <summary>The items kept behind one in the Inbox that no Notice channel has left to send.</summary>
    public static IQueryable<InboxItem> InboxItemsDoneBehind(this HasanaDbContext db) =>
        db.InboxItems.Where(item => item.InFrontId != null && !db.NoticeDeliveries.Any(delivery => delivery.InboxItemId == item.InFrontId));
}
