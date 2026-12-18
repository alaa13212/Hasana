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

    private const string TASK_FIELDS = "name,resource_subtype,approval_status,notes,html_notes,assignee.name,completed,completed_at,completed_by.name,created_at,created_by,created_by.name,"
                                       + "modified_at,due_on,due_at,start_on,likes.user.name,num_likes,num_subtasks,parent.name,memberships.project.name,memberships.section.name,"
                                       + "tags.name,followers.name,"
                                       + "custom_fields,custom_fields.name,custom_fields.resource_subtype,custom_fields.display_value,custom_fields.text_value,custom_fields.number_value,"
                                       + "custom_fields.date_value,custom_fields.enum_value.name,custom_fields.multi_enum_values.name,custom_fields.people_value.name,permalink_url,dependencies";

    private const string PROJECT_FIELDS = "name,notes,html_notes,archived,color,created_at,modified_at,due_on,start_on,completed,completed_at,owner,owner.name,team.name,members.name,"
                                          + "custom_field_settings.custom_field.name,privacy_setting";

    private const string STORY_FIELDS = "type,resource_subtype,text,html_text,created_at,created_by.name,likes.user.name,num_likes,is_pinned";

    private const string ATTACHMENT_FIELDS = "name,host,size,resource_subtype,created_at,download_url,view_url,permanent_url,parent.name";

    /// <summary>The host Asana names for a file it keeps itself, unlike one of a cloud drive.</summary>
    private const string ASANA_HOST = "asana";

    /// <summary>Whether a project's zip takes the item: the list of projects names other projects, so none does.</summary>
    public static readonly Expression<Func<RawItem, bool>> IS_ZIPPED = item => item.Kind != RawItemKind.Projects;

    private static readonly AsanaKind[] ALL =
    [
        WorkspaceList(Listed(RawItemKind.Projects, gid => Fields($"workspaces/{gid}/projects", "name,archived")), "shared/projects.json"),
        WorkspaceList(Listed(RawItemKind.Teams, gid => Fields($"workspaces/{gid}/teams", "name,description,visibility")), "shared/teams.json") with { IsOptional = true },
        WorkspaceList(Listed(RawItemKind.Users, gid => Fields($"users?workspace={gid}", "name,email,photo")), "shared/users.json"),
        WorkspaceList(Listed(RawItemKind.WorkspaceMemberships, gid => Fields($"workspaces/{gid}/workspace_memberships", "user.name,is_active,is_guest,is_admin")),
            "shared/workspace_memberships.json"),
        WorkspaceList(Listed(RawItemKind.CustomFields, gid => Fields($"workspaces/{gid}/custom_fields", "name,type,description,enum_options.name,enum_options.color,enum_options.enabled,precision")),
            "shared/custom_fields.json"),
        WorkspaceList(Listed(RawItemKind.Tags, gid => Fields($"workspaces/{gid}/tags", "name,color")), "shared/tags.json"),
        new(RawItemKind.Project, AsanaScope.Project, AsanaReading.Record, gid => Fields($"projects/{gid}", PROJECT_FIELDS)) { ZipPath = _ => "project.json" },
        new(RawItemKind.Sections, AsanaScope.Project, AsanaReading.List, gid => Fields($"projects/{gid}/sections", "name,created_at")) { ZipPath = _ => "sections.json" },
        new(RawItemKind.Tasks, AsanaScope.Project, AsanaReading.List, gid => Fields($"projects/{gid}/tasks", TASK_FIELDS))
        {
            ZipPath = _ => "tasks.json",
            Find = FoundInTasks,
        },
        new(RawItemKind.Subtasks, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/subtasks", TASK_FIELDS))
        {
            ZipPath = gid => $"tasks/{gid}/subtasks.json",
            Find = FoundInTasks,
        },
        new(RawItemKind.Stories, AsanaScope.Found, AsanaReading.List, gid => Fields($"tasks/{gid}/stories", STORY_FIELDS)) { ZipPath = gid => $"tasks/{gid}/stories.json" },
        new(RawItemKind.Attachments, AsanaScope.Found, AsanaReading.List, gid => Fields($"attachments?parent={gid}", ATTACHMENT_FIELDS))
        {
            ZipPath = gid => $"tasks/{gid}/attachments.json",
            Find = attachments => attachments.Where(IsKeptByAsana).Select(FileOf),
        },
        new(RawItemKind.File, AsanaScope.Found, AsanaReading.File, gid => Fields($"attachments/{gid}", "download_url")),
    ];

    public static AsanaKind Of(RawItemKind kind) => ALL.Single(candidate => candidate.Kind == kind);

    public static IEnumerable<AsanaKind> In(AsanaScope scope) => ALL.Where(kind => kind.Scope == scope);

    private static AsanaKind Listed(RawItemKind kind, Func<string, string> address) =>
        new(kind, AsanaScope.Workspace, AsanaReading.List, address);

    private static AsanaKind WorkspaceList(AsanaKind kind, string zipPath) =>
        kind with { ZipPath = _ => zipPath };

    private static string Fields(string path, string fields) => QueryStrings.Append(path, ("opt_fields", fields));

    /// <summary>What there is to read about each task of a list.</summary>
    private static IEnumerable<FoundItem> FoundInTasks(IEnumerable<JsonObject> tasks) => tasks.SelectMany(task =>
    {
        string gid = task["gid"]!.GetValue<string>();
        RawItemKind[] kinds = task["num_subtasks"]?.GetValue<int>() > 0
            ? [RawItemKind.Subtasks, RawItemKind.Stories, RawItemKind.Attachments]
            : [RawItemKind.Stories, RawItemKind.Attachments];
        return kinds.Select(kind => Of(kind).ItemOf(gid));
    });

    private static bool IsKeptByAsana(JsonObject attachment) => attachment["host"]?.GetValue<string>() == ASANA_HOST;

    private static FoundItem FileOf(JsonObject attachment)
    {
        string gid = attachment["gid"]!.GetValue<string>();
        string name = AttachmentName.Clean(attachment["name"]?.GetValue<string>() ?? gid);
        return new FoundItem(RawItemKind.File, gid, $"files/{gid}/{name}");
    }
}
