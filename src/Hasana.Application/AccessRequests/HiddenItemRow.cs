using Hasana.Domain.AccessRequests;

namespace Hasana.Application.AccessRequests;

/// <summary>An item a portfolio lists or a goal is connected to that the reader may not read, named only by its kind and owning team, null for an Organisation goal, and whether the reader's Access request for it is open.</summary>
public sealed record HiddenItemRow(AccessItem Item, string? TeamName, bool IsRequested)
{
    /// <summary>The row once the reader asked for the item.</summary>
    public HiddenItemRow Requested() => this with { IsRequested = true };

    /// <summary>The row of <paramref name="listing" />, asked for when its item is among <paramref name="requested" />.</summary>
    public static HiddenItemRow From(HiddenListing listing, IReadOnlySet<AccessItem> requested)
    {
        AccessItem item = AccessItem.Of(listing);
        return new HiddenItemRow(item, listing.TeamName, requested.Contains(item));
    }
}
