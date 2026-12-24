using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the dependencies a project's Timeline draws and its Calendar view flags.</summary>
internal interface IProjectDependencyLines
{
    /// <summary>The dependencies of the tasks <paramref name="request" /> names, as its reader may know of them.</summary>
    Task<ProjectDependencies> ReadAsync(DependencyLinesRequest request, CancellationToken cancellationToken);
}
