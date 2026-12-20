using Hasana.Domain.AccessRequests;
using Hasana.Domain.Projects;

namespace Hasana.Application.AccessRequests;

/// <summary>An item a portfolio lists that the reader may not read, named only by its kind and owning team, and whether the reader's Access request for it is open.</summary>
public sealed record HiddenItemRow(AccessItem Item, string TeamName, bool IsRequested)
{
    /// <summary>The row of <paramref name="project" />, whose team is loaded.</summary>
    public static HiddenItemRow OfProject(Project project, bool isRequested) => new(new AccessItem(AccessItemKind.Project, project.Id), project.Team.Name, isRequested);
}
