namespace Hasana.Server.Client.Components;

/// <summary>Which rows of a portfolio's table the person opened, kept outside the rows so that one moved into another group stays open.</summary>
public sealed class PortfolioOpenRows
{
    /// <summary>The ids of the nested portfolios opened in place.</summary>
    public HashSet<long> PortfolioIds { get; } = [];

    /// <summary>The ids of the listed items whose card on a phone shows every field.</summary>
    public HashSet<long> UnfoldedItemIds { get; } = [];
}
