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

    public static AsanaProjectView From(AsanaProject project, AsanaItemCount count) =>
        new(project.Id, project.Name, project.IsArchived, !project.IsExcluded, project.IsUnavailable, count.Stored, count.Waiting)
        {
            IsCrawled = project.Mapping is not null,
            HasTeam = project.Mapping?.TeamId is not null,
        };
}
