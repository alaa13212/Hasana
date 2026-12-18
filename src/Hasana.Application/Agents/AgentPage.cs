using System.Globalization;
using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>One page of a list an agent reads, with the cursor of the next page; no cursor on the last.</summary>
public sealed record AgentPage<T>(IReadOnlyList<T> Items, string? NextCursor = null)
{
    /// <summary>How many items a page holds.</summary>
    public const int SIZE = 50;

    /// <summary>The page of <paramref name="all" /> that <paramref name="cursor" /> asks for; refuses with <see cref="Refusal.InvalidAgentPage" />.</summary>
    public static AgentPage<T> Of(IReadOnlyList<T> all, string? cursor)
    {
        int start = 0;
        if (!string.IsNullOrEmpty(cursor) && (!int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out start) || start > all.Count))
            throw new RefusedException(Refusal.InvalidAgentPage);

        int end = Math.Min(start + SIZE, all.Count);
        return new AgentPage<T>(all.Skip(start).Take(end - start).ToList(), end < all.Count ? end.ToString(CultureInfo.InvariantCulture) : null);
    }
}
