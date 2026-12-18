using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>An Asana workspace, with its Asana id.</summary>
public sealed record AsanaWorkspace(string Gid, string Name)
{
    /// <summary>The workspace picked for <paramref name="import" />; null when none is.</summary>
    public static AsanaWorkspace? From(AsanaImport import) => import.WorkspaceGid is { } gid ? new AsanaWorkspace(gid, import.WorkspaceName!) : null;
}
