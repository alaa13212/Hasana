using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Portfolios;

/// <summary>A named collection of projects and other portfolios owned by one team, which grants nothing on what it lists.</summary>
[Index(nameof(TeamId))]
public sealed class Portfolio : INamed
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Who may read the portfolio.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the portfolio.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>The people added to the portfolio, who may read it.</summary>
    public List<PortfolioMember> Members { get; set; } = new();

    /// <summary>What the portfolio lists: projects and nested portfolios.</summary>
    public List<PortfolioItem> Items { get; set; } = new();

    /// <summary>The items listing this portfolio inside other portfolios.</summary>
    public List<PortfolioItem> Listings { get; set; } = new();
}
