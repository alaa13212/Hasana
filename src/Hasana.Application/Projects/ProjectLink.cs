using Hasana.Domain.Projects;
using Hasana.Domain.Views;

namespace Hasana.Application.Projects;

/// <summary>Where a project's page lives.</summary>
public static class ProjectLink
{
    /// <summary>The path of the projects list, which a project's page extends with its id.</summary>
    public const string ROOT = "/projects";

    /// <summary>The query name that picks a project's view.</summary>
    public const string VIEW_QUERY = "view";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that names the List view, which an address without one shows too unless the page's default holds another.</summary>
    public const string LIST_VIEW = "list";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Board view.</summary>
    public const string BOARD_VIEW = "board";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Overview tab.</summary>
    public const string OVERVIEW_VIEW = "overview";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Timeline of a Delivery project.</summary>
    public const string TIMELINE_VIEW = "timeline";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Calendar view.</summary>
    public const string CALENDAR_VIEW = "calendar";

    /// <summary>The query name that picks how many days the Calendar view shows at a time.</summary>
    public const string SPAN_QUERY = "span";

    /// <summary>The value of <see cref="SPAN_QUERY" /> that shows a week; a month has none.</summary>
    public const string WEEK_SPAN = "week";

    /// <summary>The query name that holds a day of the month or week the Calendar view shows.</summary>
    public const string DAY_QUERY = "day";

    /// <summary>The query name that picks which tasks a view shows by whether they are completed; one that starts as the page itself does has none.</summary>
    public const string SHOW_QUERY = "show";

    /// <summary>The query name that holds how many days back count as recently completed.</summary>
    public const string WINDOW_QUERY = "days";

    /// <summary>The query name that holds the day since which completed tasks show, as an ISO date.</summary>
    public const string SINCE_QUERY = "since";

    /// <summary>The query name that holds whether the closed tasks gather into one Done group.</summary>
    public const string GROUP_QUERY = "group";

    /// <summary>The value of <see cref="GROUP_QUERY" /> that gathers the closed tasks into one Done group.</summary>
    public const string DONE_GROUP = "done";

    /// <summary>The value of <see cref="GROUP_QUERY" /> that leaves the closed tasks in their sections, and of <see cref="GROUP_BY_QUERY" /> that groups by nothing, as an address without one does.</summary>
    public const string NO_GROUP = "none";

    /// <summary>The query name that holds what the tasks are grouped by inside each section.</summary>
    public const string GROUP_BY_QUERY = "by";

    /// <summary>The query name that holds what the tasks show of their Tags and Custom fields.</summary>
    public const string FIELDS_QUERY = "fields";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Decisions tab.</summary>
    public const string DECISIONS_VIEW = "decisions";

    /// <summary>The value of <see cref="VIEW_QUERY" /> that shows the Report tab.</summary>
    public const string REPORT_VIEW = "report";

    /// <summary>The query name that opens a task's pane on a project's page.</summary>
    public const string TASK_QUERY = "task";

    /// <summary>The last segment of the path of a project's settings page.</summary>
    public const string SETTINGS_SEGMENT = "settings";

    /// <summary>The segment of the path of a project's Status updates, which the composer's pages extend.</summary>
    public const string STATUS_UPDATES_SEGMENT = "status-updates";

    /// <summary>The last segment of the path that composes a new Status update.</summary>
    public const string NEW_SEGMENT = "new";

    /// <summary>The query name that picks the value a new Status update starts with.</summary>
    public const string VALUE_QUERY = "value";

    /// <summary>The last segment of the path that edits a Status update.</summary>
    public const string EDIT_SEGMENT = "edit";

    /// <summary>The segment of the path of a project's Forms page, which the page that edits a Form extends with its id.</summary>
    public const string FORMS_SEGMENT = "forms";

    /// <summary>The segment of the path of a project's Task templates page, which the page of one template extends with its id.</summary>
    public const string TASK_TEMPLATES_SEGMENT = "task-templates";

    /// <summary>The segment of the path of a project's Rules page, which the page of a Rule extends with its id.</summary>
    public const string RULES_SEGMENT = "rules";

    /// <summary>The query name that picks the tab of a Rule's page.</summary>
    public const string TAB_QUERY = "tab";

    /// <summary>The value of <see cref="TAB_QUERY" /> that shows what the Rule did; the Rule itself has none.</summary>
    public const string RUNS_TAB = "runs";

    /// <summary>The path of a project's page.</summary>
    public static string PathOf(long projectId) => $"{ROOT}/{projectId}";

    /// <summary>The path of a project's settings page.</summary>
    public static string SettingsPathOf(long projectId) => $"{PathOf(projectId)}/{SETTINGS_SEGMENT}";

    /// <summary>The path of a project's Forms page.</summary>
    public static string FormsPathOf(long projectId) => $"{PathOf(projectId)}/{FORMS_SEGMENT}";

    /// <summary>The path of the page that edits a Form of a project.</summary>
    public static string FormPathOf(long projectId, long formId) => $"{FormsPathOf(projectId)}/{formId}";

    /// <summary>The path of a project's Task templates page.</summary>
    public static string TaskTemplatesPathOf(long projectId) => $"{PathOf(projectId)}/{TASK_TEMPLATES_SEGMENT}";

    /// <summary>The path of the page of a Task template of a project.</summary>
    public static string TaskTemplatePathOf(long projectId, long templateId) => $"{TaskTemplatesPathOf(projectId)}/{templateId}";

    /// <summary>The path of a project's Rules page.</summary>
    public static string RulesPathOf(long projectId) => $"{PathOf(projectId)}/{RULES_SEGMENT}";

    /// <summary>The path of a project's page with the pane of the task <paramref name="taskId" /> open.</summary>
    public static string TaskPathOf(long projectId, long taskId) => $"{PathOf(projectId)}?{TASK_QUERY}={taskId}";

    /// <summary>The path of a project's page showing its Overview tab.</summary>
    public static string OverviewPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={OVERVIEW_VIEW}";

    /// <summary>The path of a project's Overview tab with the pane of the task <paramref name="taskId" /> open.</summary>
    public static string OverviewTaskPathOf(long projectId, long taskId) => $"{OverviewPathOf(projectId)}&{TASK_QUERY}={taskId}";

    /// <summary>The path of a project's page showing its Decisions tab.</summary>
    public static string DecisionsPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={DECISIONS_VIEW}";

    /// <summary>The path of a project's page showing its Report tab.</summary>
    public static string ReportPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={REPORT_VIEW}";

    /// <summary>The path of the page that composes a new Status update of a project.</summary>
    public static string NewStatusUpdatePathOf(long projectId) => $"{PathOf(projectId)}/{STATUS_UPDATES_SEGMENT}/{NEW_SEGMENT}";

    /// <summary>The path of the page that composes a new Status update of a project, starting with <paramref name="value" /> chosen.</summary>
    public static string NewStatusUpdatePathOf(long projectId, StatusUpdateValue value) => $"{NewStatusUpdatePathOf(projectId)}?{VALUE_QUERY}={value}";

    /// <summary>The path of the page that edits a Status update of a project.</summary>
    public static string StatusUpdateEditPathOf(long projectId, long statusUpdateId) => $"{PathOf(projectId)}/{STATUS_UPDATES_SEGMENT}/{statusUpdateId}/{EDIT_SEGMENT}";

    /// <summary>The path of a project's page showing its Board view.</summary>
    public static string BoardPathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={BOARD_VIEW}";

    /// <summary>The path of a Delivery project's page showing its Timeline.</summary>
    public static string TimelinePathOf(long projectId) => $"{PathOf(projectId)}?{VIEW_QUERY}={TIMELINE_VIEW}";

    /// <summary>The path of a project's page showing its Calendar view, <paramref name="span" /> at a time, on today.</summary>
    public static string CalendarPathOf(long projectId, CalendarSpan span = CalendarSpan.Month)
    {
        string path = $"{PathOf(projectId)}?{VIEW_QUERY}={CALENDAR_VIEW}";
        return span == CalendarSpan.Week ? $"{path}&{SPAN_QUERY}={WEEK_SPAN}" : path;
    }
}
