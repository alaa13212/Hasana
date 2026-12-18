using Hasana.Domain.Import;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Where Asana's API has what each item of the Raw crawl holds, and where the item lies in a zip.</summary>
internal static class AsanaPaths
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

    /// <summary>The address, below the API's root, the item of <paramref name="kind" /> about <paramref name="gid" /> is read from; lists of the workspace take its id.</summary>
    public static string Of(RawItemKind kind, string gid) => kind switch
    {
        RawItemKind.Projects => Fields($"workspaces/{gid}/projects", "name,archived"),
        RawItemKind.Teams => Fields($"workspaces/{gid}/teams", "name,description,visibility"),
        RawItemKind.Users => Fields($"users?workspace={gid}", "name,email,photo"),
        RawItemKind.WorkspaceMemberships => Fields($"workspaces/{gid}/workspace_memberships", "user.name,is_active,is_guest,is_admin"),
        RawItemKind.CustomFields => Fields($"workspaces/{gid}/custom_fields", "name,type,description,enum_options.name,enum_options.color,enum_options.enabled,precision"),
        RawItemKind.Tags => Fields($"workspaces/{gid}/tags", "name,color"),
        RawItemKind.Project => Fields($"projects/{gid}", PROJECT_FIELDS),
        RawItemKind.Sections => Fields($"projects/{gid}/sections", "name,created_at"),
        RawItemKind.Tasks => Fields($"projects/{gid}/tasks", TASK_FIELDS),
        RawItemKind.Subtasks => Fields($"tasks/{gid}/subtasks", TASK_FIELDS),
        RawItemKind.Stories => Fields($"tasks/{gid}/stories", STORY_FIELDS),
        RawItemKind.Attachments => Fields($"attachments?parent={gid}", ATTACHMENT_FIELDS),
        RawItemKind.File => Fields($"attachments/{gid}", "download_url"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Where the list or record of <paramref name="kind" /> lies in a zip.</summary>
    public static string ZipPathOf(RawItemKind kind, string gid) => kind switch
    {
        RawItemKind.Projects => "shared/projects.json",
        RawItemKind.Teams => "shared/teams.json",
        RawItemKind.Users => "shared/users.json",
        RawItemKind.WorkspaceMemberships => "shared/workspace_memberships.json",
        RawItemKind.CustomFields => "shared/custom_fields.json",
        RawItemKind.Tags => "shared/tags.json",
        RawItemKind.Project => "project.json",
        RawItemKind.Sections => "sections.json",
        RawItemKind.Tasks => "tasks.json",
        RawItemKind.Subtasks => $"tasks/{gid}/subtasks.json",
        RawItemKind.Stories => $"tasks/{gid}/stories.json",
        RawItemKind.Attachments => $"tasks/{gid}/attachments.json",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string Fields(string path, string fields) => QueryStrings.Append(path, ("opt_fields", fields));
}
