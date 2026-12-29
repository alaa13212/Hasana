using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;

namespace Hasana.Infrastructure.Agents;

/// <summary>A list an agent's call holds, with what a refusal calls it and how many entries it has, none when it is left out.</summary>
internal readonly record struct AgentList(string Name, int? Count)
{
    /// <summary>The most entries of a list with no limit of its own.</summary>
    public const int MAX_ENTRIES = 100;

    /// <summary>The most entries one call takes in the list.</summary>
    public int Max { get; init; } = MAX_ENTRIES;

    /// <summary>
    ///     Whether a call names several tasks in <paramref name="taskIds" /> and not one by <paramref name="taskId" />; refuses with
    ///     <see cref="Refusal.AgentTasksUnclear" /> unless it does exactly one of the two, an empty list naming none.
    /// </summary>
    public static bool HasSeveralTasks(long? taskId, IReadOnlyList<long>? taskIds)
    {
        bool isList = taskIds is { Count: > 0 };
        if (isList == taskId is not null)
            throw new RefusedException(Refusal.AgentTasksUnclear);

        RequireWithinLimits(new AgentList(nameof(taskIds), taskIds?.Count) { Max = SelectionLimits.MAX_COUNT });
        return isList;
    }

    /// <summary>Refuses a call for several tasks that names none in <paramref name="taskIds" />, or more than one call takes.</summary>
    public static void RequireSeveralTasks(IReadOnlyList<long> taskIds) => _ = HasSeveralTasks(null, taskIds);

    /// <summary>Refuses with <see cref="AgentListTooLongException" />, naming the first of <paramref name="lists" /> longer than its limit, if any is.</summary>
    public static void RequireWithinLimits(params ReadOnlySpan<AgentList> lists)
    {
        foreach (AgentList list in lists)
        {
            if (list.Count > list.Max)
                throw new AgentListTooLongException(JsonNamingPolicy.CamelCase.ConvertName(list.Name), list.Max);
        }
    }
}
