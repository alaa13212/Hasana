namespace Hasana.Application.Import;

/// <summary>What is read beside a load of the Raw crawl into Hasana to show it.</summary>
/// <param name="Added">What the load added.</param>
/// <param name="UnmadeLinks">The links between tasks its failed link step could not make; none for any other load.</param>
public readonly record struct ImportLoadReadout(ImportAdded Added, UnmadeImportLinks UnmadeLinks)
{
    /// <summary>The portfolios it brings in, those it leaves out not counted.</summary>
    public ImportLoadTally Portfolios { get; init; }

    /// <summary>The goals it brings in.</summary>
    public ImportLoadTally Goals { get; init; }
}
