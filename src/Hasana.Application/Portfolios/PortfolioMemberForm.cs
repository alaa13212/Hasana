using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Portfolios;

/// <summary>What adding or removing a Portfolio member asks.</summary>
public sealed class PortfolioMemberForm
{
    public long PortfolioId { get; set; }

    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.UnknownPerson)]
    public long? PersonId { get; set; }
}
