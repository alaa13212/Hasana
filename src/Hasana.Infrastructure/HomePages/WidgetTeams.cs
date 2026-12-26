using Hasana.Application.HomePages;
using Hasana.Application.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class WidgetTeams(HasanaDbContext db, ICurrentSession session) : IWidgetTeams
{
    public async Task<IReadOnlyList<Team>> ReadAsync(WidgetTeamsQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = query.TeamIds?.ToArray() ?? await ReadOwnAsync(cancellationToken);
        return await db.Teams.AsNoTracking().InUse().Where(team => teamIds.Contains(team.Id)).OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
    }

    private async Task<long[]> ReadOwnAsync(CancellationToken cancellationToken) =>
        (await db.ReadTeamTreeAsync(cancellationToken)).TeamsWith(TeamRight.WorkOnProjects, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken));
}
