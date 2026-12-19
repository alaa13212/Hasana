using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>A load of the Raw crawl into Hasana as its page shows it: its kind and state, how many of its projects are in, when it began and ended and what it added.</summary>
public sealed record ImportLoadView(ImportLoadKind Kind, ImportLoadState State, int ProjectCount, int DoneProjects, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, ImportAdded Added)
{
    /// <summary>The view of <paramref name="load" />, whose projects are loaded.</summary>
    public static ImportLoadView From(ImportLoad load, ImportAdded added) =>
        new(load.Kind, load.State, load.Projects.Count, load.Projects.Count(project => project.IsDone), load.StartedAt, load.EndedAt, added);
}
