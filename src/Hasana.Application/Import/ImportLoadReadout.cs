namespace Hasana.Application.Import;

/// <summary>What is read beside a load of the Raw crawl into Hasana to show it.</summary>
/// <param name="Added">What the load added.</param>
/// <param name="UnmadeLinks">The links its failed link step could not make; none for any other load.</param>
public readonly record struct ImportLoadReadout(ImportAdded Added, UnmadeImportLinks UnmadeLinks)
{
    /// <summary>How many portfolios the load brings in, those it leaves out not counted.</summary>
    public int PortfolioCount { get; init; }

    /// <summary>How many of those are in.</summary>
    public int DonePortfolios { get; init; }
}
