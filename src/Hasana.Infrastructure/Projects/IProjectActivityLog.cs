using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Writes a project's activity history.</summary>
internal interface IProjectActivityLog
{
    /// <summary>Adds an entry for a change the Actor makes to the project with <paramref name="projectId" /> now, Hasana when nobody is behind it, saved with the next save, and returns it.</summary>
    ProjectActivity Record(long projectId, ProjectActivityChange change);
}
