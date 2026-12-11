namespace Hasana.Application.Projects;

/// <summary>Where a project's page lives.</summary>
public static class ProjectLink
{
    /// <summary>The path of the projects list, which a project's page extends with its id.</summary>
    public const string ROOT = "/projects";

    /// <summary>The query name that picks a project's view.</summary>
    public const string VIEW_QUERY = "view";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Board view; the List view has none.</summary>
    public const string BOARD_VIEW = "board";

    /// <summary>The path of a project's page.</summary>
    public static string PathOf(long projectId) => $"{ROOT}/{projectId}";

    /// <summary>The path of a project's page showing its Board view.</summary>
    public static string BoardPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={BOARD_VIEW}";
}
