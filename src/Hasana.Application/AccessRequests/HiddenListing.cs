namespace Hasana.Application.AccessRequests;

/// <summary>A project or portfolio, one of the two ids set, that a portfolio lists or a goal is connected to and the reader may not read, with the name of its team.</summary>
public sealed class HiddenListing
{
    /// <summary>The id of the listing, which grows in the order items were added.</summary>
    public long Id { get; init; }

    public long? ProjectId { get; init; }

    public long? PortfolioId { get; init; }

    public string TeamName { get; init; } = string.Empty;
}
