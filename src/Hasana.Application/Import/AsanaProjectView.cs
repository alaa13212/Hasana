using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>A project of the Asana workspace, with how many items its Raw crawl has stored and how many still wait.</summary>
public sealed record AsanaProjectView(long Id, string Name, bool IsArchived, bool IsIncluded, bool IsUnavailable, int StoredItems, int WaitingItems)
{
    /// <summary>Whether a crawl took the project, which gives it a row of the mapping.</summary>
    public bool IsCrawled { get; init; }

    /// <summary>Whether a finished load brought the project into Hasana.</summary>
    public bool IsImported { get; init; }

    /// <summary>Whether the project's row of the mapping has a Hasana team.</summary>
    public bool HasTeam { get; init; }

    /// <summary>Where the Sign-off of the project's row of the mapping stands; null while it has no row.</summary>
    public MappingSignOff? SignOff { get; init; }

    /// <summary>Whether Asana refused the latest crawl of the project its list of tasks, so an import brings those of an earlier crawl or none.</summary>
    public bool HasRefusedTasks { get; init; }

    /// <summary>The view of <paramref name="project" />, which needs its mapping row loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static AsanaProjectView From(AsanaProject project, AsanaProjectReadout readout) =>
        new(project.Id, project.Name, project.IsArchived, !project.IsExcluded, project.IsUnavailable, readout.Count.Stored, readout.Count.Waiting)
        {
            IsCrawled = project.Mapping is not null,
            IsImported = readout.IsImported,
            HasTeam = project.Mapping?.TeamId is not null,
            SignOff = project.Mapping?.SignOff,
            HasRefusedTasks = readout.HasRefusedTasks,
        };
}
