using System.Text.Json;
using Hasana.Application.Agents;

namespace Hasana.Infrastructure.Agents;

/// <summary>A list an agent's call holds, with the name of the property it is in and how many entries it has, none when it is left out.</summary>
internal readonly record struct AgentList(string Property, int? Count)
{
    /// <summary>The most entries of a list with no limit of its own.</summary>
    private const int MAX_ENTRIES = 100;

    /// <summary>The most entries one call takes in the list.</summary>
    public int Max { get; init; } = MAX_ENTRIES;

    /// <summary>Refuses with <see cref="AgentListTooLongException" />, naming the first of <paramref name="lists" /> longer than its limit, if any is.</summary>
    public static void RequireWithinLimits(params ReadOnlySpan<AgentList> lists)
    {
        foreach (AgentList list in lists)
        {
            if (list.Count > list.Max)
                throw new AgentListTooLongException(JsonNamingPolicy.CamelCase.ConvertName(list.Property), list.Max);
        }
    }
}
