using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>One page of a list Asana answers, with the offset of the page after it; null on the last.</summary>
internal readonly record struct AsanaPage(JsonArray Records, string? Next)
{
    /// <summary>Appends a copy of each record of the page to <paramref name="records" />.</summary>
    public void AddTo(JsonArray records)
    {
        foreach (JsonNode? record in Records)
            records.Add(record?.DeepClone());
    }
}
