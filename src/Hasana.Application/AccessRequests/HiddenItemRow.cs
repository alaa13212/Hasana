using Hasana.Domain.AccessRequests;
using Hasana.Domain.Portfolios;

namespace Hasana.Application.AccessRequests;

/// <summary>An item a portfolio lists that the reader may not read, named only by its kind and owning team, and whether the reader's Access request for it is open.</summary>
public sealed record HiddenItemRow(AccessItem Item, string TeamName, bool IsRequested)
{
    /// <summary>The row of <paramref name="listing" />, whose project or nested portfolio is loaded with its team, asked for when it is among <paramref name="requested" />.</summary>
    public static HiddenItemRow From(PortfolioItem listing, IReadOnlySet<AccessItem> requested)
    {
        AccessItem item = AccessItem.Of(listing.ProjectId, listing.NestedPortfolioId);
        return new HiddenItemRow(item, (listing.Project?.Team ?? listing.NestedPortfolio!.Team).Name, requested.Contains(item));
    }
}
