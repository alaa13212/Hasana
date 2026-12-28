using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class AsanaProjectQueryExtensions
{
    /// <summary>The ids of the Hasana projects, trashed ones too, that the Asana projects linked in <paramref name="texts" /> became, by Asana id.</summary>
    public static async Task<Dictionary<string, long>> ReadAsanaProjectIdsAsync(this HasanaDbContext db, IEnumerable<string> texts, CancellationToken cancellationToken)
    {
        string[] gids = texts.SelectMany(AsanaProjectLinks.LINKS.GidsIn).Distinct().ToArray();
        if (gids.Length == 0)
            return new Dictionary<string, long>();

        return (await db.Projects.IgnoreQueryFilters().AsNoTracking().Where(project => project.AsanaGid != null && gids.Contains(project.AsanaGid)).OrderBy(project => project.Id)
                .Select(project => new { project.Id, Gid = project.AsanaGid! }).ToListAsync(cancellationToken))
            .DistinctBy(project => project.Gid).ToDictionary(project => project.Gid, project => project.Id);
    }
}
