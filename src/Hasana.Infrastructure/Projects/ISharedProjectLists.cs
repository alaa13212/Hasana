using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the list of a project once for the many who ask for it at the same moment, as when one change reaches everyone who has the project open.</summary>
internal interface ISharedProjectLists
{
    /// <summary>The list <paramref name="key" /> names of <paramref name="project" />, a Delivery project the caller has made sure they may read, no older than this call.</summary>
    Task<ProjectListRows> ReadAsync(ProjectListKey key, Project project, CancellationToken cancellationToken);
}
