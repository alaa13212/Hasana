namespace Hasana.Infrastructure.Projects;

/// <summary>Which tasks a project's List shows.</summary>
internal interface IProjectListHomes
{
    /// <summary>The homes in <paramref name="request" />'s project that its List shows under its query to a reader with its scope, in no set order, and the filter and window days it used.</summary>
    Task<ProjectListHomes> ReadAsync(ProjectListRequest request, CancellationToken cancellationToken);

    /// <summary>The completion filter <paramref name="request" /> has its project's List narrowed by, before a condition asks for completed tasks.</summary>
    Task<ListCompletion> ReadCompletionAsync(ProjectListRequest request, CancellationToken cancellationToken);
}
