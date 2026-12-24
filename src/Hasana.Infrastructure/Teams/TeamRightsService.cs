using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamRightsService(HasanaDbContext db) : ITeamRights
{
    public async Task<TeamRights> GetAsync(long personId, long teamId, CancellationToken cancellationToken) =>
        await db.ReadRightsAsync(await db.ReadStandingAsync(personId, cancellationToken), teamId, cancellationToken);

    public async Task<IReadOnlyDictionary<long, TeamRights>> GetEachAsync(long personId, IEnumerable<long> teamIds, CancellationToken cancellationToken) =>
        await db.ReadRightsAsync(await db.ReadStandingAsync(personId, cancellationToken), teamIds, cancellationToken);
}
