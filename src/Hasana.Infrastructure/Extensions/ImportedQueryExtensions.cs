using Hasana.Domain;
using Hasana.Domain.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class ImportedQueryExtensions
{
    /// <summary>The ids of those of <paramref name="rows" /> made from the Asana records <paramref name="gids" />, by their Asana ids.</summary>
    public static Task<Dictionary<string, long>> ReadIdsByGidAsync<T>(this IQueryable<T> rows, string[] gids, CancellationToken cancellationToken) where T : class, IImported, INamed =>
        rows.Where(row => gids.Contains(row.AsanaGid)).Select(row => new { row.Id, Gid = row.AsanaGid! }).ToDictionaryAsync(row => row.Gid, row => row.Id, cancellationToken);
}
