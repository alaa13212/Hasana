using Hasana.Application.Refusals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamOrderExtensions
{
    /// <summary>The team with <paramref name="teamId" /> and every team below it, sub-teams by name; refuses when there is no such team.</summary>
    public static async Task<TeamSubtree> ReadTeamSubtreeAsync(this HasanaDbContext db, long teamId, CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        return new TeamSubtree(tree, teams.InTreeOrder(teams.Single(team => team.Id == teamId)).ToList());
    }

    /// <summary><paramref name="top" /> and every team below it among <paramref name="teams" />, each before its own sub-teams, which keep the list's order.</summary>
    public static IEnumerable<Team> InTreeOrder(this IReadOnlyList<Team> teams, Team top) =>
        teams.Where(team => team.ParentId == top.Id).SelectMany(teams.InTreeOrder).Prepend(top);
}
