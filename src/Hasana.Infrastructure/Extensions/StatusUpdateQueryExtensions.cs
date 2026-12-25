using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class StatusUpdateQueryExtensions
{
    /// <summary><paramref name="updates" /> newest first: the latest posted first, and of two posted at once the later made.</summary>
    public static IOrderedQueryable<TUpdate> NewestFirst<TUpdate>(this IQueryable<TUpdate> updates) where TUpdate : class, IStatusUpdate =>
        updates.OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id);

    /// <summary>Those of <paramref name="updates" /> on the projects <paramref name="scope" /> lets the caller read.</summary>
    public static IQueryable<StatusUpdate> ReadableIn(this IQueryable<StatusUpdate> updates, ReadScope scope) => updates.WherePart(update => update.Project, scope.Projects);

    /// <summary>The one of <paramref name="updates" /> with <paramref name="statusUpdateId" />; refuses with <see cref="Refusal.UnknownStatusUpdate" /> when none has it.</summary>
    public static async Task<TUpdate> FindStatusUpdateAsync<TUpdate>(this IQueryable<TUpdate> updates, long statusUpdateId, CancellationToken cancellationToken) where TUpdate : class, IStatusUpdate =>
        await updates.SingleOrDefaultAsync(update => update.Id == statusUpdateId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownStatusUpdate);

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
