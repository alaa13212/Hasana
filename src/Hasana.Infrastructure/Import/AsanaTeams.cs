using Hasana.Domain.Extensions;
using Hasana.Domain.Import;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaTeams(HasanaDbContext db) : IAsanaTeams
{
    public async Task<IReadOnlyDictionary<string, long>> ReadAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        string[] wanted = names.Distinct().ToArray();
        if (wanted.Length == 0)
            return new Dictionary<string, long>();

        var counts = await db.ProjectMappings.Crawled().Where(row => row.TeamId != null && wanted.Contains(row.AsanaTeamName))
            .GroupBy(row => new { Name = row.AsanaTeamName!, TeamId = row.TeamId!.Value })
            .Select(team => new { team.Key.Name, team.Key.TeamId, Count = team.Count() })
            .ToListAsync(cancellationToken);
        ILookup<string, KeyValuePair<long, int>> projectsByTeam = counts.ToLookup(count => count.Name, count => KeyValuePair.Create(count.TeamId, count.Count));
        List<Team> teams = await db.Teams.AsNoTracking().Where(team => team.RetiredAt == null).ToListAsync(cancellationToken);
        Dictionary<string, long> became = new();
        foreach (string name in wanted)
        {
            if ((projectsByTeam[name].ToDictionary().KeyWithMost() ?? TeamNameMatch.Best(name, teams)?.Id) is { } teamId)
                became[name] = teamId;
        }

        return became;
    }
}
