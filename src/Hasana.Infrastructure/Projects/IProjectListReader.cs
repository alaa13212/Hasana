namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the list of a project.</summary>
internal interface IProjectListReader
{
    /// <summary>What <paramref name="source" />, the homes of a project the caller has made sure the reader may read, shows any of its readers.</summary>
    Task<ProjectListRows> ReadAsync(ProjectListSource source, CancellationToken cancellationToken);
}
