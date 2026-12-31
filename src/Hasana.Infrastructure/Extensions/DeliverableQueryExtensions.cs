using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads what Deliverables are told apart by.</summary>
internal static class DeliverableQueryExtensions
{
    /// <summary>What heads each Deliverable of the reviews that those with <paramref name="deliverableIds" /> are in, by its id; none for one that is gone.</summary>
    public static async Task<IReadOnlyDictionary<long, DeliverableHeading>> ReadHeadingsAsync(this HasanaDbContext db, IReadOnlyCollection<long> deliverableIds, CancellationToken cancellationToken)
    {
        if (deliverableIds.Count == 0)
            return new Dictionary<long, DeliverableHeading>();

        var deliverables = await db.Deliverables
            .Where(deliverable => db.Deliverables.Any(asked => deliverableIds.Contains(asked.Id) && asked.ReviewId == deliverable.ReviewId))
            .OrderBy(deliverable => deliverable.Id)
            .Select(deliverable => new { deliverable.Id, deliverable.ReviewId, deliverable.Name, KindName = deliverable.Kind!.Name, Carries = (DeliverableCarries?)deliverable.Kind!.Carries })
            .ToListAsync(cancellationToken);
        return deliverables.GroupBy(deliverable => deliverable.ReviewId)
            .SelectMany(review => review.Zip(DeliverableHeading.ListOf(review.Select(deliverable => new HeadedDeliverable(deliverable.Name, deliverable.Carries is { } carries ? (deliverable.KindName, carries) : null)).ToList())))
            .ToDictionary(headed => headed.First.Id, headed => headed.Second);
    }

    /// <summary>The one of <paramref name="headings" /> that tells the Deliverable with <paramref name="deliverableId" /> from others; null for none, and for a Deliverable that is gone.</summary>
    public static DeliverableHeading? TellingOf(this IReadOnlyDictionary<long, DeliverableHeading> headings, long deliverableId) =>
        headings.TryGetValue(deliverableId, out DeliverableHeading heading) && heading.IsTelling ? heading : null;
}
