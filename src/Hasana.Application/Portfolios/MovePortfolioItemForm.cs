namespace Hasana.Application.Portfolios;

/// <summary>What moving an item in a portfolio asks: the item by its <c>ItemId</c>, and the item it goes before, null for the end.</summary>
public sealed class MovePortfolioItemForm
{
    public long PortfolioId { get; set; }

    public long ItemId { get; set; }

    public long? BeforeItemId { get; set; }
}
