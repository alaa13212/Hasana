namespace Hasana.Application.Portfolios;

/// <summary>What saving the grouping a portfolio opens with asks: one of its Dropdown fields, or null for no grouping.</summary>
public sealed class PortfolioGroupingForm
{
    public long PortfolioId { get; set; }

    public long? FieldId { get; set; }
}
