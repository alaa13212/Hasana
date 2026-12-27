using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     A load of the Raw crawl into Hasana as its page shows it: its kind and state, how many of its projects, portfolios and goals are in, when it began and ended, what it added and the links it could
///     not make.
/// </summary>
public sealed record ImportLoadView(ImportLoadKind Kind, ImportLoadState State, int ProjectCount, int DoneProjects, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, ImportAdded Added)
{
    /// <summary>The portfolios the load brings in, those it leaves out not counted.</summary>
    public ImportLoadTally Portfolios { get; init; }

    /// <summary>The goals the load brings in.</summary>
    public ImportLoadTally Goals { get; init; }

    /// <summary>Whether what the load added stays in Hasana: once it finished, or failed only in its link step.</summary>
    public bool IsKept { get; init; }

    /// <summary>The links between tasks its failed link step could not make; none for any other load.</summary>
    public UnmadeImportLinks UnmadeLinks { get; init; } = UnmadeImportLinks.NONE;

    /// <summary>The view of <paramref name="load" />, whose projects are loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static ImportLoadView From(ImportLoad load, ImportLoadReadout readout) =>
        new(load.Kind, load.State, load.Projects.Count, load.Projects.Count(project => project.IsDone), load.StartedAt, load.EndedAt, readout.Added)
        {
            IsKept = load.IsKept,
            UnmadeLinks = readout.UnmadeLinks,
            Portfolios = readout.Portfolios,
            Goals = readout.Goals,
        };
}
