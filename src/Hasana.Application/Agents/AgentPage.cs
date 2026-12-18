using System.Globalization;

namespace Hasana.Application.Agents;

/// <summary>One page of a list an agent reads, with the cursor of the next page, none on the last, and how many there are in all when known.</summary>
public sealed record AgentPage<T>(IReadOnlyList<T> Items, string? NextCursor = null, int? Total = null)
{
    /// <summary>How many items a page holds.</summary>
    public const int SIZE = 50;

    /// <summary>The page that holds <paramref name="items" /> at <paramref name="slice" />.</summary>
    public static AgentPage<T> At(IReadOnlyList<T> items, AgentSlice slice) =>
        new(items, slice.Offset + items.Count < slice.Total ? (slice.Offset + items.Count).ToString(CultureInfo.InvariantCulture) : null, slice.Total);
}

/// <summary>Where a page lies in a list: the items before it and the items in all.</summary>
public readonly record struct AgentSlice(int Offset, int Total);
