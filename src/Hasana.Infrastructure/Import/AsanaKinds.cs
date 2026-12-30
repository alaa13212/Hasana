using System.Linq.Expressions;
using System.Text.Json.Nodes;
using Hasana.Domain.Attachments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Every kind of item of the Raw crawl.</summary>
internal static class AsanaKinds
{
    public const string WORKSPACES = "workspaces";

    /// <summary>The values of the custom fields of a task, a project, a portfolio or a goal.</summary>
    private const string FIELD_VALUES = "custom_fields,custom_fields.name,custom_fields.display_value,custom_fields.text_value,custom_fields.number_value,custom_fields.date_value.date,"
                                        + "custom_fields.date_value.date_time,custom_fields.enum_value.name,custom_fields.multi_enum_values.name";

    /// <summary>The custom fields a project or a portfolio lists, with the type, format and options of each.</summary>
    private const string FIELD_SETTINGS = "custom_field_settings.custom_field.name,custom_field_settings.custom_field.type,custom_field_settings.custom_field.resource_subtype,custom_field_settings.custom_field.format,"
                                          + "custom_field_settings.custom_field.enum_options.name";

    private const string TASK_FIELDS = "name,resource_subtype,approval_status,notes,html_notes,assignee.name,completed,completed_at,completed_by.name,created_at,created_by,created_by.name,"
                                       + "modified_at,due_on,due_at,start_on,start_at,likes.user.name,num_likes,num_subtasks,parent.name,memberships.project.name,memberships.section.name,"
                                       + "tags.name,followers.name," + FIELD_VALUES + ",custom_fields.resource_subtype,custom_fields.people_value.name,permalink_url,dependencies,dependents";

    private const string PROJECT_FIELDS = "name,notes,html_notes,archived,color,created_at,modified_at,due_on,start_on,completed,completed_at,owner,owner.name,owner.resource_type,team.name,members.name,members.resource_type,"
                                          + "privacy_setting,created_from_template.name," + FIELD_SETTINGS + "," + FIELD_VALUES;

    private const string DEPENDENCY_FIELDS = "name,dependency_type";

    private const string STORY_FIELDS = "type,resource_subtype,text,html_text,created_at,created_by.name,likes.user.name,num_likes,is_pinned";

    private const string ATTACHMENT_FIELDS = "name,host,size,resource_subtype,created_at,download_url,view_url,permanent_url,parent.name";

    private const string PORTFOLIO_FIELDS = "name,archived,color,owner.name,owner.resource_type,members.name,members.resource_type,privacy_setting,public,start_on,due_on,permalink_url,created_at,created_by.name,"
                                            + FIELD_SETTINGS + "," + FIELD_VALUES;

    private const string STATUS_UPDATE_FIELDS = "status_type,title,text,html_text,author.name,created_by.name,created_at,modified_at,parent,resource_subtype,likes.user.name,num_likes";

    private const string MEMBER_FIELDS = "access_level,member.name,member.resource_type";

    private const string GOAL_FIELDS = "name,notes,html_notes,owner.name,owner.resource_type,followers.name,followers.resource_type,team.name,is_workspace_level,start_on,due_on,time_period.start_on,time_period.end_on,time_period.period,time_period.display_name,"
                                       + "status,privacy_setting,metric.unit,metric.currency_code,metric.precision,metric.progress_source,metric.is_custom_weight,metric.initial_number_value,metric.target_number_value,"
                                       + "metric.current_number_value,metric.current_display_value," + FIELD_VALUES;

    private const string GOAL_CONNECTION_FIELDS = "resource_subtype,contribution_weight,supporting_resource.name,supporting_resource.resource_type,supporting_resource.resource_subtype";

    private const string TASK_TEMPLATE_FIELDS = "name,template.memberships.project.name";

    /// <summary>What a task template gives of its task and of each of its subtasks.</summary>
    private const string TEMPLATE_TASK_FIELDS = "name,task_resource_subtype,description,html_description,relative_start_on,relative_due_on,followers.name,followers.resource_type,attachments.name,attachments.resource_subtype,dependencies," + FIELD_VALUES;

    /// <summary>How many tasks may be above a subtask in Asana.</summary>
    private const int MAX_SUBTASK_DEPTH = 5;

    private const string PROJECT_TEMPLATE_FIELDS = "name,team.name,requested_roles.name";

    private const string PHOTO_FIELDS = "photo,photo.image_1024x1024,photo.image_128x128";

    /// <summary>The type Asana names for a portfolio among the items of another.</summary>
    private const string PORTFOLIO_TYPE = "portfolio";

    /// <summary>The host Asana names for a file it keeps itself, unlike one of a cloud drive.</summary>
    private const string ASANA_HOST = "asana";

    /// <summary>Whether a project's zip takes the item: every one but the list of projects, which names other projects.</summary>
    public static readonly Expression<Func<RawItem, bool>> IS_ZIPPED = item => item.Kind != RawItemKind.Projects;

    /// <summary>The kinds that hold what the crawl reads about each portfolio.</summary>
    private static readonly RawItemKind[] PORTFOLIO_KINDS = [RawItemKind.Portfolio, RawItemKind.PortfolioItems, RawItemKind.PortfolioMembers];

    /// <summary>The kinds that hold what the crawl reads about each task.</summary>
    private static readonly RawItemKind[] TASK_KINDS = [RawItemKind.Subtasks, RawItemKind.Stories, RawItemKind.Attachments, RawItemKind.File, RawItemKind.Dependencies, RawItemKind.Dependents];

    private static readonly AsanaKind[] ALL =
    [
        new(RawItemKind.Projects, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"workspaces/{gid}/projects", "name,archived")) { ZipPath = _ => "shared/projects.json" },
        new(RawItemKind.Teams, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"workspaces/{gid}/teams", "name,description,visibility"))
        {
            ZipPath = _ => "shared/teams.json",
            Find = teams => teams.Select(team => team.GidOf()).OfType<string>().Select(gid => Of(RawItemKind.ProjectTemplates).ItemOf(gid)),
            WhenRefused = WhenRefused.LeaveOut,
        },
        new(RawItemKind.Users, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"users?workspace={gid}", "name,email," + PHOTO_FIELDS))
        {
            ZipPath = _ => "shared/users.json",
            Find = FoundInUsers,
        },
        new(RawItemKind.WorkspaceMemberships, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"workspaces/{gid}/workspace_memberships", "user.name,is_active,is_guest,is_admin"))
            { ZipPath = _ => "shared/workspace_memberships.json" },
        new(RawItemKind.CustomFields, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"workspaces/{gid}/custom_fields", "name,type,format,description,enum_options.name,enum_options.color,enum_options.enabled,precision"))
            { ZipPath = _ => "shared/custom_fields.json" },
        new(RawItemKind.Tags, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"workspaces/{gid}/tags", "name,color")) { ZipPath = _ => "shared/tags.json" },
        new(RawItemKind.Portfolios, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"portfolios?workspace={gid}", PORTFOLIO_FIELDS))
        {
            ZipPath = _ => "shared/portfolios.json",
            Find = portfolios => portfolios.SelectMany(portfolio => FoundInPortfolio(portfolio.GidOf()!)),
            KeptWithList = PORTFOLIO_KINDS,
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.SharedPortfolios, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"portfolio_memberships?user=me&workspace={gid}", "portfolio.name"))
        {
            ZipPath = _ => "shared/shared_portfolios.json",
            Find = memberships => FoundPortfolios(memberships.Select(membership => membership["portfolio"])),
            KeptWithList = PORTFOLIO_KINDS,
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.StarredPortfolios, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"users/me/favorites?resource_type={PORTFOLIO_TYPE}&workspace={gid}", "name"))
        {
            ZipPath = _ => "shared/starred_portfolios.json",
            Find = FoundPortfolios,
            KeptWithList = PORTFOLIO_KINDS,
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.Goals, AsanaScope.Workspace, AsanaReading.List, gid => Fields($"goals?workspace={gid}", GOAL_FIELDS))
        {
            ZipPath = _ => "shared/goals.json",
            Find = goals => goals.SelectMany(goal => FoundInGoal(goal.GidOf()!)),
            KeptWithList = [RawItemKind.GoalConnections, RawItemKind.GoalMembers, RawItemKind.GoalStatusUpdates],
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.Project, AsanaScope.Project, AsanaReading.Record, gid => Fields($"projects/{gid}", PROJECT_FIELDS))
        {
            ZipPath = _ => "project.json",
            HasPlan = project => PlannedDates.Of(project).HasAny,
        },
        new(RawItemKind.Sections, AsanaScope.Project, AsanaReading.List, gid => Fields($"projects/{gid}/sections", "name,created_at")) { ZipPath = _ => "sections.json" },
        new(RawItemKind.Tasks, AsanaScope.Project, AsanaReading.List, gid => Fields($"projects/{gid}/tasks", TASK_FIELDS))
        {
            ZipPath = _ => "tasks.json",
            Find = FoundInTasks,
            KeptWithList = TASK_KINDS,
            HasPlan = HasMilestone,
        },
        new(RawItemKind.Subtasks, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/subtasks", TASK_FIELDS))
        {
            ZipPath = gid => $"tasks/{gid}/subtasks.json",
            Find = FoundInTasks,
            KeptWithList = TASK_KINDS,
            HasPlan = HasMilestone,
        },
        new(RawItemKind.Stories, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/stories", STORY_FIELDS)) { ZipPath = gid => $"tasks/{gid}/stories.json" },
        new(RawItemKind.Attachments, AsanaScope.Found, AsanaReading.List, gid => Fields($"attachments?parent={gid}", ATTACHMENT_FIELDS))
        {
            ZipPath = gid => $"tasks/{gid}/attachments.json",
            Find = attachments => attachments.Where(IsKeptByAsana).Select(FileOf),
        },
        new(RawItemKind.File, AsanaScope.Found, AsanaReading.File, gid => Fields($"attachments/{gid}", "download_url")) { NamedFile = AsanaFile.AttachedAs },
        new(RawItemKind.Portfolio, AsanaScope.Found, AsanaReading.Record, gid => Fields($"portfolios/{gid}", PORTFOLIO_FIELDS)) { ZipPath = gid => $"shared/portfolios/{gid}/portfolio.json" },
        new(RawItemKind.PortfolioItems, AsanaScope.Found, AsanaReading.List, gid => Fields($"portfolios/{gid}/items", "name,resource_type,resource_subtype"))
        {
            ZipPath = gid => $"shared/portfolios/{gid}/items.json",
            Find = FoundInPortfolioItems,
        },
        new(RawItemKind.PortfolioMembers, AsanaScope.Found, AsanaReading.List, gid => Fields($"memberships?parent={gid}", MEMBER_FIELDS))
            { ZipPath = gid => $"shared/portfolios/{gid}/members.json" },
        new(RawItemKind.StatusUpdates, AsanaScope.Project, AsanaReading.List, gid => Fields($"status_updates?parent={gid}", STATUS_UPDATE_FIELDS))
        {
            ZipPath = _ => "status_updates.json",
            HasPlan = updates => updates.RecordsOf().Any(),
        },
        new(RawItemKind.Dependencies, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/dependencies", DEPENDENCY_FIELDS)) { ZipPath = gid => $"tasks/{gid}/dependencies.json" },
        new(RawItemKind.Dependents, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/dependents", DEPENDENCY_FIELDS)) { ZipPath = gid => $"tasks/{gid}/dependents.json" },
        new(RawItemKind.GoalConnections, AsanaScope.Found, AsanaReading.List, gid => Fields($"goal_relationships?supported_goal={gid}", GOAL_CONNECTION_FIELDS))
            { ZipPath = gid => $"shared/goals/{gid}/connections.json" },
        new(RawItemKind.GoalMembers, AsanaScope.Found, AsanaReading.List, gid => Fields($"memberships?parent={gid}", MEMBER_FIELDS)) { ZipPath = gid => $"shared/goals/{gid}/members.json" },
        new(RawItemKind.GoalStatusUpdates, AsanaScope.Found, AsanaReading.List, gid => Fields($"status_updates?parent={gid}", STATUS_UPDATE_FIELDS)) { ZipPath = gid => $"shared/goals/{gid}/status_updates.json" },
        new(RawItemKind.TaskTemplates, AsanaScope.Project, AsanaReading.List, gid => Fields($"task_templates?project={gid}", "name"))
        {
            ZipPath = _ => "task_templates.json",
            Find = templates => templates.Select(template => template.GidOf()).OfType<string>().Select(gid => Of(RawItemKind.TaskTemplate).ItemOf(gid)),
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.TaskTemplate, AsanaScope.Found, AsanaReading.Record, gid => Fields($"task_templates/{gid}", TaskTemplateFields()))
        {
            ZipPath = gid => $"task_templates/{gid}.json",
            Find = templates => templates.SelectMany(TemplateNode.OutlineOf).SelectMany(node => node.Attachments).Where(attachment => attachment.GidOf() is not null)
                .Select(attachment => IsKeptByAsana(attachment) ? FileOf(attachment) : Of(RawItemKind.TaskTemplateLink).ItemOf(attachment.GidOf()!)),
        },
        new(RawItemKind.TaskTemplateLink, AsanaScope.Found, AsanaReading.Record, gid => Fields($"attachments/{gid}", ATTACHMENT_FIELDS)) { ZipPath = gid => $"task_templates/links/{gid}.json" },
        new(RawItemKind.ProjectTemplates, AsanaScope.Found, AsanaReading.List, gid => Fields($"project_templates?team={gid}", PROJECT_TEMPLATE_FIELDS))
        {
            ZipPath = gid => $"shared/project_templates/{gid}.json",
            WhenRefused = WhenRefused.NoneOutsidePlan,
        },
        new(RawItemKind.Photo, AsanaScope.Found, AsanaReading.File, gid => Fields($"users/{gid}", PHOTO_FIELDS))
        {
            NamedFile = AsanaFile.PhotoOf,
            WhenRefused = WhenRefused.LeaveOut,
        },
    ];

    /// <summary>The kinds the workspace has one list of that not every plan of Asana offers.</summary>
    public static RawItemKind[] PlanLists => In(AsanaScope.Workspace).Where(kind => kind.WhenRefused == WhenRefused.NoneOutsidePlan).Select(kind => kind.Kind).ToArray();

    /// <summary>The kinds of list of a project or task whose items an earlier crawl read stay while Asana refuses the list.</summary>
    public static RawItemKind[] KeepingLists => ALL.Where(kind => kind.Scope != AsanaScope.Workspace && kind.KeptWithList.Count > 0).Select(kind => kind.Kind).ToArray();

    public static AsanaKind Of(RawItemKind kind) => ALL.Single(candidate => candidate.Kind == kind);

    public static IEnumerable<AsanaKind> In(AsanaScope scope) => ALL.Where(kind => kind.Scope == scope);

    /// <summary>Whether Asana keeps the file of <paramref name="attachment" />, which a task template lists without a host, unlike a link.</summary>
    public static bool IsKeptByAsana(JsonObject attachment) => (attachment["host"] ?? attachment["resource_subtype"]).AsText() == ASANA_HOST;

    private static string Fields(string path, string fields) => QueryStrings.Append(path, ("opt_fields", fields));

    /// <summary>The fields of a task template, those of its subtasks at every depth among them.</summary>
    private static string TaskTemplateFields()
    {
        string[] fields = TEMPLATE_TASK_FIELDS.Split(',');
        IEnumerable<string> prefixes = Enumerable.Range(0, MAX_SUBTASK_DEPTH + 1).Select(depth => "template." + string.Concat(Enumerable.Repeat("subtasks.", depth)));
        return string.Join(',', prefixes.SelectMany(prefix => fields.Select(field => prefix + field)).Prepend(TASK_TEMPLATE_FIELDS));
    }

    /// <summary>Whether a task of the list is a milestone.</summary>
    private static bool HasMilestone(JsonNode tasks) => tasks.RecordsOf().Any(task => task["resource_subtype"].AsText() == TaskNode.MILESTONE_SUBTYPE);

    /// <summary>What there is to read about each task of a list.</summary>
    private static IEnumerable<FoundItem> FoundInTasks(IEnumerable<JsonObject> tasks) => tasks.SelectMany(task =>
    {
        string gid = task["gid"]!.GetValue<string>();
        List<RawItemKind> kinds = [RawItemKind.Stories, RawItemKind.Attachments];
        if (task["num_subtasks"]?.GetValue<int>() > 0)
            kinds.Add(RawItemKind.Subtasks);

        if (task["dependencies"].RecordsOf().Any())
            kinds.Add(RawItemKind.Dependencies);

        if (task["dependents"].RecordsOf().Any())
            kinds.Add(RawItemKind.Dependents);

        return kinds.Select(kind => Of(kind).ItemOf(gid));
    });

    /// <summary>The photo of each user of a list who has one.</summary>
    private static IEnumerable<FoundItem> FoundInUsers(IEnumerable<JsonObject> users)
    {
        foreach (JsonObject user in users)
        {
            if (user.GidOf() is { } gid && AsanaFile.PhotoOf(user) is { } photo)
                yield return new FoundItem(RawItemKind.Photo, gid, $"shared/photos/{gid}{photo.Extension}") { Version = photo.Version };
        }
    }

    /// <summary>What there is to read about a portfolio besides its record.</summary>
    private static IEnumerable<FoundItem> FoundInPortfolio(string gid) => [Of(RawItemKind.PortfolioItems).ItemOf(gid), Of(RawItemKind.PortfolioMembers).ItemOf(gid)];

    /// <summary>What there is to read about a goal besides its record.</summary>
    private static IEnumerable<FoundItem> FoundInGoal(string gid) => [Of(RawItemKind.GoalConnections).ItemOf(gid), Of(RawItemKind.GoalMembers).ItemOf(gid), Of(RawItemKind.GoalStatusUpdates).ItemOf(gid)];

    /// <summary>What there is to read about each portfolio a portfolio holds, its record among it.</summary>
    private static IEnumerable<FoundItem> FoundInPortfolioItems(IEnumerable<JsonObject> items) => FoundPortfolios(items.Where(item => item["resource_type"].AsText() == PORTFOLIO_TYPE));

    /// <summary>What there is to read about each of <paramref name="portfolios" />, its record among it.</summary>
    private static IEnumerable<FoundItem> FoundPortfolios(IEnumerable<JsonNode?> portfolios) => portfolios
        .Select(portfolio => portfolio.GidOf())
        .OfType<string>()
        .SelectMany(gid => FoundInPortfolio(gid).Prepend(Of(RawItemKind.Portfolio).ItemOf(gid)));

    private static FoundItem FileOf(JsonObject attachment)
    {
        string gid = attachment["gid"]!.GetValue<string>();
        string name = AttachmentName.Clean(attachment["name"]?.GetValue<string>() ?? gid);
        return new FoundItem(RawItemKind.File, gid, $"files/{gid}/{name}");
    }
}
