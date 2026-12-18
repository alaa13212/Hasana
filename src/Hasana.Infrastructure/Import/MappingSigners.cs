using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingSigners(HasanaDbContext db) : IMappingSigners
{
    public async Task<Dictionary<long, MappingSigner>> ReadAsync(IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        Dictionary<long, long[]> leads = await db.ReadNearestLeadsAsync(teamIds, cancellationToken);
        long[] admins = leads.Values.Any(ids => ids.Length == 0)
            ? await db.People.Where(person => person.IsWorkspaceAdmin && person.DeactivatedAt == null).Select(person => person.Id).ToArrayAsync(cancellationToken)
            : [];
        return leads.ToDictionary(pair => pair.Key, pair => pair.Value.Length > 0 ? new MappingSigner(pair.Value, false) : new MappingSigner(admins, true));
    }
}
