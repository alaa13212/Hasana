using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class StatusUpdateQueryExtensions
{
    /// <summary><paramref name="updates" /> newest first: the latest posted first, and of two posted at once the later made.</summary>
    public static IOrderedQueryable<TUpdate> NewestFirst<TUpdate>(this IQueryable<TUpdate> updates) where TUpdate : class, IStatusUpdate =>
        updates.OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id);

    /// <summary>Those of <paramref name="updates" /> that projects have their status from, at most one for each: its latest, unless that one gives it none.</summary>
    public static IQueryable<StatusUpdate> GivingStatus(this IQueryable<StatusUpdate> updates) =>
        updates.Where(StatusUpdate.GIVES_STATUS)
            .Where(update => !updates.Any(later => later.ProjectId == update.ProjectId && (later.PostedAt > update.PostedAt || (later.PostedAt == update.PostedAt && later.Id > update.Id))));

    /// <summary>Those of <paramref name="updates" /> on the projects <paramref name="scope" /> lets the caller read.</summary>
    public static IQueryable<StatusUpdate> ReadableIn(this IQueryable<StatusUpdate> updates, ReadScope scope) => updates.WherePart(update => update.Project, scope.Projects);

    /// <summary>The one of <paramref name="updates" /> with <paramref name="statusUpdateId" />; refuses with <see cref="Refusal.UnknownStatusUpdate" /> when none has it.</summary>
    public static async Task<TUpdate> FindStatusUpdateAsync<TUpdate>(this IQueryable<TUpdate> updates, long statusUpdateId, CancellationToken cancellationToken) where TUpdate : class, IStatusUpdate =>
        await updates.SingleOrDefaultAsync(update => update.Id == statusUpdateId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownStatusUpdate);
}
