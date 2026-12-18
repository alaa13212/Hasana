using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A crawled task with its subtasks, its stories and the attachments Asana lists for it.</summary>
internal sealed record TaskNode(JsonObject Task, IReadOnlyList<TaskNode> Children, JsonArray Stories, JsonArray Attachments)
{
    /// <summary>The Asana id of the task.</summary>
    public string Gid => Task["gid"]!.GetValue<string>();

    /// <summary>The tags Asana lists on the task itself.</summary>
    public IEnumerable<JsonObject> Tags => Task["tags"].RecordsOf();

    /// <summary>The node and every node below it.</summary>
    public IEnumerable<TaskNode> WithDescendants() => Children.SelectMany(child => child.WithDescendants()).Prepend(this);

    /// <summary>The Asana users the task itself names: its assignee, followers and likers, and the authors and likers of its stories.</summary>
    public IEnumerable<AsanaPerson> People()
    {
        IEnumerable<JsonNode?> users = [Task["assignee"], .. Task["followers"].RecordsOf(), .. Task["likes"].RecordsOf().Select(like => like["user"]),
            .. Stories.RecordsOf().Select(story => story["created_by"]), .. Stories.RecordsOf().SelectMany(story => story["likes"].RecordsOf().Select(like => like["user"]))];
        return users.Select(AsanaPerson.Of).OfType<AsanaPerson>();
    }
}
