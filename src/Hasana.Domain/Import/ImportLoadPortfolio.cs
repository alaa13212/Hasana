using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A crawled portfolio a load brings in, or an archived one it lists in the Import report as left out, and whether it already has.</summary>
[PrimaryKey(nameof(LoadId), nameof(PortfolioId))]
public sealed class ImportLoadPortfolio
{
    public long LoadId { get; set; }

    /// <summary>The id of the crawled Asana portfolio.</summary>
    public long PortfolioId { get; set; }

    /// <summary>The id of the team the portfolio goes to, as its row stood when the load started; null for an archived one, which is left out.</summary>
    public long? TeamId { get; set; }

    /// <summary>Where the portfolio stands among the load's portfolios, counting from 1; one inside another comes before it.</summary>
    public int Position { get; set; }

    public bool IsDone { get; set; }

    public ImportLoad Load { get; set; } = null!;

    public AsanaPortfolio Portfolio { get; set; } = null!;

    public Team? Team { get; set; }
}
