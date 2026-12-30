using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads the reasons people gave for the changes Inbox items tell of.</summary>
internal static class GivenReasonExtensions
{
    /// <summary>The reason given with the latest change of <paramref name="kinds" /> that the task of each item had when the item was made, by the id of the item.</summary>
    public static async Task<IReadOnlyDictionary<long, string?>> ReadReasonsAsync(this HasanaDbContext db, long[] itemIds, ActivityKind[] kinds, CancellationToken cancellationToken) =>
        itemIds.Length == 0
            ? new Dictionary<long, string?>()
            : await db.InboxItems.Where(item => itemIds.Contains(item.Id)).Select(item => new
            {
                item.Id,
                Reason = db.TaskActivities.Where(entry => entry.TaskId == item.TaskId && kinds.Contains(entry.Kind) && entry.At <= item.CreatedAt).OrderByDescending(entry => entry.Id)
                    .Select(entry => entry.Kind == ActivityKind.Declined || entry.Kind == ActivityKind.ReviewDeclined ? entry.To : entry.Kind == ActivityKind.DueDateChanged ? entry.Reason : null).FirstOrDefault(),
            }).ToDictionaryAsync(item => item.Id, item => item.Reason, cancellationToken);
}
