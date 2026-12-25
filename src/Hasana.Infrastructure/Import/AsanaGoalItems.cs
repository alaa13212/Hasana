using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Everything connected to a goal in Asana.</summary>
/// <param name="Shared">The items Asana names, each once, in its order.</param>
/// <param name="WithheldWeights">The weights of the items Asana does not name.</param>
internal sealed record AsanaGoalItems(IReadOnlyList<AsanaGoalItem> Shared, IReadOnlyList<decimal> WithheldWeights)
{
    public static readonly AsanaGoalItems NONE = new([], []);

    /// <summary>What the goal relationships <paramref name="records" /> connect.</summary>
    public static AsanaGoalItems Of(JsonNode? records)
    {
        ILookup<bool, JsonObject> byShared = records.RecordsOf().ToLookup(record => record["supporting_resource"].GidOf() is not null);
        return new AsanaGoalItems(byShared[true].Select(AsanaGoalItem.Of).DistinctBy(item => item.Gid).ToList(), byShared[false].Select(AsanaGoalItem.WeightOf).ToList());
    }
}
