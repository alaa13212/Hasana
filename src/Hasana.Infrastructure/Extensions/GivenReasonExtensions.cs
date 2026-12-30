using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads the reasons people gave for the changes Inbox items tell of.</summary>
internal static class GivenReasonExtensions
{
    /// <summary>The changes a person tells the reason of to whoever is told that they made them.</summary>
    public static readonly ActivityKind[] REASONED = [ActivityKind.Declined, ActivityKind.ReviewDeclined, ActivityKind.ReturnedToIntake];

    /// <summary>Whether a notice of <paramref name="kind" /> tells of one of <see cref="REASONED" />.</summary>
    public static bool HasReason(this NoticeKind kind) => kind is NoticeKind.Declined or NoticeKind.ReviewDeclined or NoticeKind.ReturnedToIntake;

    /// <summary>The reason given with the latest change of <paramref name="kinds" /> that the task of each item had when the item was made, by the id of the item.</summary>
    public static async Task<IReadOnlyDictionary<long, string?>> ReadReasonsAsync(this HasanaDbContext db, long[] itemIds, ActivityKind[] kinds, CancellationToken cancellationToken) =>
        itemIds.Length == 0
            ? new Dictionary<long, string?>()
            : await db.InboxItems.Where(item => itemIds.Contains(item.Id)).Select(item => new
            {
                item.Id,
                Reason = db.TaskActivities.Where(entry => entry.TaskId == item.TaskId && kinds.Contains(entry.Kind) && entry.At <= item.CreatedAt).OrderByDescending(entry => entry.Id)
                    .Select(entry => REASONED.Contains(entry.Kind) ? entry.To : entry.Kind == ActivityKind.DueDateChanged ? entry.Reason : null).FirstOrDefault(),
            }).ToDictionaryAsync(item => item.Id, item => item.Reason, cancellationToken);
}
