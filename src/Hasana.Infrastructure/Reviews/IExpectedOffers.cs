using Hasana.Application.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads what an Expected deliverable that is not on a task yet, in a template or a Rule, is picked from.</summary>
internal interface IExpectedOffers
{
    /// <summary>The kinds that <paramref name="place" /> offers, and the teams and the people the caller may name there to approve one: themselves, those near them and its required reviewers, by name.</summary>
    Task<ExpectedOfferReadout> ReadAsync(ExpectedOfferPlace place, CancellationToken cancellationToken);
}
