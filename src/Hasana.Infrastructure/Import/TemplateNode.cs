using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The task a crawled task template makes, or one of its subtasks, with how many tasks are above it.</summary>
internal sealed record TemplateNode(JsonObject Task, int Depth)
{
    private const string APPROVAL_SUBTYPE = "approval";

    private const string SECTION_SUBTYPE = "section";

    /// <summary>The attachments Asana lists for the task, a link without its address.</summary>
    public IReadOnlyList<JsonObject> Attachments { get; init; } = Task["attachments"].RecordsOf().ToList();

    public string? Name => Task["name"].AsText();

    public bool IsMilestone => Subtype == TaskNode.MILESTONE_SUBTYPE;

    public bool IsApproval => Subtype == APPROVAL_SUBTYPE;

    /// <summary>Whether it is a heading among subtasks, no task.</summary>
    public bool IsHeading => Subtype == SECTION_SUBTYPE;

    public AsanaWriting Writing => new(Task["description"].AsText(), Task["html_description"].AsText());

    public IEnumerable<AsanaPerson> Followers => Task["followers"].RecordsOf().Select(AsanaPerson.OfUser).OfType<AsanaPerson>();

    private string? Subtype => Task["task_resource_subtype"].AsText();

    /// <summary>The task that <paramref name="template" />, Asana's record of a task template, makes, then its subtasks, each after the one it is under; none for a record that holds no task.</summary>
    public static IReadOnlyList<TemplateNode> OutlineOf(JsonObject template)
    {
        List<TemplateNode> outline = new();
        if (template["template"] is JsonObject task)
            AddWithSubtasks(task, 0);

        return outline;

        void AddWithSubtasks(JsonObject node, int depth)
        {
            outline.Add(new TemplateNode(node, depth));
            foreach (JsonObject subtask in node["subtasks"].RecordsOf())
                AddWithSubtasks(subtask, depth + 1);
        }
    }
}
