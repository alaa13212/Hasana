using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Extensions;

internal static class StatusUpdateQueryExtensions
{
    /// <summary><paramref name="updates" /> newest first: the latest posted first, and of two posted at once the later made.</summary>
    public static IOrderedQueryable<StatusUpdate> NewestFirst(this IQueryable<StatusUpdate> updates) =>
        updates.OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id);
}
