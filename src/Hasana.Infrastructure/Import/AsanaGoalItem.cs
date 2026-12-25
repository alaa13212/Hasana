using System.Text.Json.Nodes;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Something connected to a goal in Asana.</summary>
/// <param name="Type">What Asana calls it, such as a goal or a task; null when it did not say.</param>
/// <param name="Weight">How much it counts there beside the others; 0 for not at all.</param>
internal readonly record struct AsanaGoalItem(string Gid, string Name, string? Type, decimal Weight)
{
    private const string GOAL = "goal";

    private const string PROJECT = "project";

    private const string TASK = "task";

    public bool IsTask => Type == TASK;

    /// <summary>What the goal relationships <paramref name="records" /> connect, each once, in Asana's order.</summary>
    public static IReadOnlyList<AsanaGoalItem> ListOf(JsonNode? records) => records.RecordsOf().Where(record => record["supporting_resource"].GidOf() is not null).Select(Of).DistinctBy(item => item.Gid).ToList();

    /// <summary>Whether the item counted in Asana towards a goal that arrives measured by <paramref name="measure" />.</summary>
    public bool CountedFor(GoalMeasure measure) => Weight > 0 && IsOfKindCountedBy(measure);

    /// <summary>Whether a goal measured by <paramref name="measure" /> counts items of this type.</summary>
    public bool IsOfKindCountedBy(GoalMeasure measure) => Type switch
    {
        GOAL => GoalMeasureKindExtensions.FROM_SUBGOALS.Contains(measure.Kind),
        PROJECT => measure.Kind == GoalMeasureKind.Milestones,
        _ => false,
    };

    private static AsanaGoalItem Of(JsonObject record)
    {
        JsonNode item = record["supporting_resource"]!;
        string gid = item.GidOf()!;
        return new AsanaGoalItem(gid, item["name"].AsText().NullIfBlank() ?? gid, item["resource_type"].AsText(), Math.Max(0, record["contribution_weight"].AsNumber() ?? GoalConnection.DEFAULT_WEIGHT));
    }
}
