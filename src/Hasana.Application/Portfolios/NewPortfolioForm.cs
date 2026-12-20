using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>What creating a portfolio asks: its name, the team that owns it, who may read it and the people it is shared with.</summary>
public sealed class NewPortfolioForm
{
    [ValidDisplayName(Refusal.MissingPortfolioName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the owning team; null until one is picked.</summary>
    [Chosen(Refusal.UnknownTeam)]
    public long? TeamId { get; set; }

    [DefinedValue(Refusal.UnknownProjectVisibility)]
    public ProjectVisibility Visibility { get; set; } = ProjectVisibility.Public;

    /// <summary>The ids of the people the portfolio is shared with from the start, who become its Portfolio members.</summary>
    public IReadOnlyList<long> MemberIds { get; set; } = [];
}
