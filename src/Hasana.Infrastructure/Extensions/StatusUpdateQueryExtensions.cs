using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class StatusUpdateQueryExtensions
{
    /// <summary><paramref name="updates" /> newest first: the latest posted first, and of two posted at once the later made.</summary>
    public static IOrderedQueryable<StatusUpdate> NewestFirst(this IQueryable<StatusUpdate> updates) =>
        updates.OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id);

    /// <summary>How the latest Status update of each project among <paramref name="projectIds" /> says it is going, by the project's id; a project without one is left out.</summary>
    public static Task<Dictionary<long, StatusUpdateValue>> LatestStatusesAsync(this HasanaDbContext db, IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken) =>
        db.StatusUpdates.Where(update => projectIds.Contains(update.ProjectId))
            .GroupBy(update => update.ProjectId)
            .Select(updates => updates.OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id).Select(update => new { update.ProjectId, update.Value }).First())
            .ToDictionaryAsync(latest => latest.ProjectId, latest => latest.Value, cancellationToken);

    /// <summary>The status of the project with <paramref name="projectId" /> among <paramref name="statuses" />; null for none.</summary>
    public static StatusUpdateValue? StatusOf(this IReadOnlyDictionary<long, StatusUpdateValue> statuses, long projectId) =>
        statuses.TryGetValue(projectId, out StatusUpdateValue status) ? status : null;
}
