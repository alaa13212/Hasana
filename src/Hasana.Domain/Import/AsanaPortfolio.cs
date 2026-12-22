using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A portfolio of the picked Asana workspace as the latest finished crawl read it, with the Hasana team a workspace admin sends it to.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaPortfolio
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Whether it is archived in Asana, so no import brings it in.</summary>
    public bool IsArchived { get; set; }

    /// <summary>The id of the Hasana team a workspace admin chose for the portfolio; null until one did.</summary>
    public long? TeamId { get; set; }

    public Team? Team { get; set; }

    /// <summary>What the portfolio lists in Asana.</summary>
    public List<AsanaPortfolioItem> Items { get; set; } = new();

    /// <summary>
    ///     The id of the team the portfolio goes to: the one chosen, else the one most of its projects go to, as <paramref name="projectsByTeam" /> counts them by the ids of their
    ///     teams; null when none is chosen and two teams tie or no project goes to any.
    /// </summary>
    public long? TeamGiven(IReadOnlyDictionary<long, int> projectsByTeam)
    {
        if (TeamId is not null || projectsByTeam.Count == 0)
            return TeamId;

        int most = projectsByTeam.Values.Max();
        long[] owners = projectsByTeam.Where(team => team.Value == most).Select(team => team.Key).ToArray();
        return owners.Length == 1 ? owners[0] : null;
    }
}
