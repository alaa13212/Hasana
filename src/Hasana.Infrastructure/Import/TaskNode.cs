using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>A crawled task with its subtasks, its stories and the attachments Asana lists for it.</summary>
internal sealed record TaskNode(JsonObject Task, IReadOnlyList<TaskNode> Children, JsonArray Stories, JsonArray Attachments)
{
    /// <summary>The Asana id of the task.</summary>
    public string Gid => Task["gid"]!.GetValue<string>();

    /// <summary>The node and every node below it.</summary>
    public IEnumerable<TaskNode> WithDescendants() => Children.SelectMany(child => child.WithDescendants()).Prepend(this);
}
