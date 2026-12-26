using Hasana.Application.AccessRequests;
using Hasana.Domain.AccessRequests;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>How many items of one kind are connected to something without the agent's person being allowed to read them.</summary>
public sealed record AgentHiddenItems(AccessItemKind Kind, int Count)
{
    /// <summary>The kinds of <paramref name="rows" />, each once with its count.</summary>
    public static IReadOnlyList<AgentHiddenItems> ListOf(IEnumerable<HiddenItemRow> rows) =>
        rows.GroupBy(row => row.Item.Kind).OrderBy(kind => kind.Key).Select(kind => new AgentHiddenItems(kind.Key, kind.Count())).ToList();
}
