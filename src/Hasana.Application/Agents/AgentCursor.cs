using System.Globalization;
using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>The cursor an agent sends back for the next page of a list: how many items come before it.</summary>
public static class AgentCursor
{
    /// <summary>The number of items before the page <paramref name="cursor" /> asks for, 0 for none; refuses with <see cref="Refusal.InvalidAgentPage" />.</summary>
    public static int Read(string? cursor) =>
        string.IsNullOrEmpty(cursor) ? 0 : int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out int offset) ? offset : throw new RefusedException(Refusal.InvalidAgentPage);
}
