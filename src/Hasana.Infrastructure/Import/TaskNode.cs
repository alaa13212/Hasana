using System.Text.Json.Nodes;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A crawled task with the Asana ids of its subtasks, its stories and the attachments Asana lists for it.</summary>
internal sealed record TaskNode(JsonObject Task, IReadOnlyList<string> SubtaskGids, JsonArray Stories, JsonArray Attachments)
{
    /// <summary>The subtype Asana names for a milestone.</summary>
    public const string MILESTONE_SUBTYPE = "milestone";

    private const string APPROVAL_SUBTYPE = "approval";

    private const string COMMENT_STORY = "comment";

    /// <summary>The dependencies of the task on others and of others on it.</summary>
    public IReadOnlyList<AsanaDependency> Dependencies { get; init; } = [];

    /// <summary>What the attachments built so far became, by their Asana ids.</summary>
    public Dictionary<string, Attachment> ArrivedAttachments { get; } = new();

    /// <summary>The Asana id of the task.</summary>
    public string Gid => Task["gid"]!.GetValue<string>();

    /// <summary>Whether Asana made the task an approval: a subtask a person is asked to approve, reject or ask changes of.</summary>
    public bool IsApproval => Task["resource_subtype"].AsText() == APPROVAL_SUBTYPE;

    /// <summary>Whether the task is a milestone in Asana.</summary>
    public bool IsMilestone => Task["resource_subtype"].AsText() == MILESTONE_SUBTYPE;

    /// <summary>The Asana id of the user the task is assigned to; null for none.</summary>
    public string? AssigneeGid => Task["assignee"].GidOf();

    /// <summary>The Asana id of the user asked to approve, for an approval; null otherwise.</summary>
    public string? ApproverGid => IsApproval ? AssigneeGid : null;

    /// <summary>The stories of the task that are comments.</summary>
    public IEnumerable<JsonObject> Comments => Stories.RecordsOf().Where(story => story["type"].AsText() == COMMENT_STORY);

    /// <summary>The tags Asana lists on the task itself.</summary>
    public IEnumerable<JsonObject> Tags => Task["tags"].RecordsOf();

    /// <summary>The Asana users the notes and the comments of the task mention.</summary>
    public IEnumerable<AsanaPerson> Mentioned() => Comments.Select(AsanaWriting.TextOf).Prepend(AsanaWriting.NotesOf(Task)).SelectMany(writing => writing.Mentioned);

    /// <summary>The Asana users the task itself names: its assignee, followers and likers, and the authors and likers of its stories.</summary>
    public IEnumerable<AsanaPerson> People()
    {
        IEnumerable<JsonNode?> users = [Task["assignee"], .. Task["followers"].RecordsOf(), .. Task["likes"].RecordsOf().Select(like => like["user"]),
            .. Stories.RecordsOf().Select(story => story["created_by"]), .. Stories.RecordsOf().SelectMany(story => story["likes"].RecordsOf().Select(like => like["user"]))];
        return users.Select(AsanaPerson.Of).OfType<AsanaPerson>();
    }
}
