using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>A project of the Asana workspace, with how many items its Raw crawl has stored and how many still wait.</summary>
public sealed record AsanaProjectView(long Id, string Name, bool IsArchived, bool IsIncluded, bool IsUnavailable, int StoredItems, int WaitingItems)
{
    public static AsanaProjectView From(AsanaProject project, AsanaItemCount count) =>
        new(project.Id, project.Name, project.IsArchived, !project.IsExcluded, project.IsUnavailable, count.Stored, count.Waiting);
}
