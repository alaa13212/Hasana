using Hasana.Application.Refusals;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamQueryExtensions
{
    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" /> unless a team has <paramref name="teamId" />.</summary>
    public static async Task RequireTeamAsync(this HasanaDbContext db, long? teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);
    }
}
