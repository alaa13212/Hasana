using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingSigners(HasanaDbContext db) : IMappingSigners
{
    public async Task<Dictionary<long, MappingSigner>> ReadAsync(IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        Dictionary<long, long[]> leads = await db.ReadNearestLeadsAsync(teamIds, cancellationToken);
        long[]? admins = null;
        Dictionary<long, MappingSigner> signers = [];
        foreach ((long teamId, long[] ids) in leads)
        {
            admins ??= ids.Length > 0 ? null : await db.People.Where(person => person.IsWorkspaceAdmin && person.DeactivatedAt == null).Select(person => person.Id).ToArrayAsync(cancellationToken);
            signers[teamId] = ids.Length > 0 ? new MappingSigner(ids, false) : new MappingSigner(admins!, true);
        }

        return signers;
    }
}
