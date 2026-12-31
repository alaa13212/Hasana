using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads what Deliverables are told apart by.</summary>
internal static class DeliverableQueryExtensions
{
    /// <summary>What heads each Deliverable of the reviews that those with <paramref name="deliverableIds" /> are in, by its id.</summary>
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
            .SelectMany(review => review.Zip(DeliverableHeading.ListOf(review.Select(deliverable => (deliverable.Name, deliverable.Carries is { } carries ? (deliverable.KindName, carries) : ((string, DeliverableCarries)?)null)).ToList())))
            .ToDictionary(headed => headed.First.Id, headed => headed.Second);
    }
}
