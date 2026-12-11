namespace Hasana.Application.Projects;

/// <summary>Where a project's page lives.</summary>
public static class ProjectLink
{
    /// <summary>The path of the projects list, which a project's page extends with its id.</summary>
    public const string ROOT = "/projects";

    /// <summary>The path of a project's page.</summary>
    public static string PathOf(long projectId) => $"{ROOT}/{projectId}";
}
