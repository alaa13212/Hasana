namespace Hasana.Infrastructure.Import;

/// <summary>A listed task with every task the crawl lists below it, each held once whatever number of tasks list it, also when they list each other.</summary>
internal sealed class TaskTree(IReadOnlyList<TaskNode> nodes)
{
    private readonly Dictionary<string, TaskNode> _byGid = nodes.ToDictionary(node => node.Gid);

    /// <summary>The listed task.</summary>
    public TaskNode Root => Nodes[0];

    /// <summary>The listed task and every task below it.</summary>
    public IReadOnlyList<TaskNode> Nodes => nodes;

    /// <summary>The tasks the crawl lists as subtasks of <paramref name="node" />, in the order it lists them.</summary>
    public IEnumerable<TaskNode> SubtasksOf(TaskNode node) => node.SubtaskGids.Select(gid => _byGid[gid]);
}
