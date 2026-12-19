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

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Overview tab.</summary>
    public const string OVERVIEW_VIEW = "overview";

    /// <summary>The query name that opens a task's pane on a project's page.</summary>
    public const string TASK_QUERY = "task";

    /// <summary>The last segment of the path of a project's settings page.</summary>
    public const string SETTINGS_SEGMENT = "settings";

    /// <summary>The path of a project's page.</summary>
    public static string PathOf(long projectId) => $"{ROOT}/{projectId}";

    /// <summary>The path of a project's settings page.</summary>
    public static string SettingsPathOf(long projectId) => $"{PathOf(projectId)}/{SETTINGS_SEGMENT}";

    /// <summary>The path of a project's page with the pane of the task <paramref name="taskId" /> open.</summary>
    public static string TaskPathOf(long projectId, long taskId) => $"{PathOf(projectId)}?{TASK_QUERY}={taskId}";

    /// <summary>The path of a project's page showing its Overview tab.</summary>
    public static string OverviewPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={OVERVIEW_VIEW}";

    /// <summary>The path of a project's page showing its Board view.</summary>
    public static string BoardPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={BOARD_VIEW}";
}
