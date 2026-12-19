using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamOrderExtensions
{
    /// <summary><paramref name="top" /> and every team below it among <paramref name="teams" />, each before its own sub-teams, which keep the list's order.</summary>
    public static IEnumerable<Team> InTreeOrder(this IReadOnlyList<Team> teams, Team top) =>
        teams.Where(team => team.ParentId == top.Id).SelectMany(teams.InTreeOrder).Prepend(top);
}
