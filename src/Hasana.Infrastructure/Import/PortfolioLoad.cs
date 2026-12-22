namespace Hasana.Infrastructure.Import;

/// <summary>Which crawled portfolio to bring into Hasana, and for which load.</summary>
internal readonly record struct PortfolioLoad(long LoadId, long AsanaPortfolioId);
