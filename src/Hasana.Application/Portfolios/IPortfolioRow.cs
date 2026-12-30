namespace Hasana.Application.Portfolios;

/// <summary>A project or nested portfolio a portfolio lists.</summary>
public interface IPortfolioRow
{
    /// <summary>The id by which the portfolio lists it.</summary>
    long ItemId { get; }

    /// <summary>The values it has for the portfolio's Portfolio fields.</summary>
    IReadOnlyList<PortfolioFieldAnswer> Values { get; }
}
