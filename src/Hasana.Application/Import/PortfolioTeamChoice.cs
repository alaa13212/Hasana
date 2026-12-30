using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Import;

/// <summary>The Hasana team a crawled portfolio goes to.</summary>
public sealed class PortfolioTeamChoice
{
    public long PortfolioId { get; set; }

    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }
}
