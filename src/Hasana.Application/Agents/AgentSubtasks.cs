using System.Globalization;
using Hasana.Application.Appreciations;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>One page of a task's subtasks, under every section it has, with the cursor of the next page, none on the last, and how many subtasks there are in all.</summary>
public sealed record AgentSubtasks(IReadOnlyList<AgentSection> Sections, string? NextCursor, int Total)
{
    /// <summary>The page <paramref name="slice" /> says, with what was <paramref name="given" /> to each subtask.</summary>
    public static AgentSubtasks From(AgentSubtaskSlice slice, ILookup<long, GivenAppreciation> given)
    {
        int total = slice.Sections.Sum(section => section.Tasks.Count);
        HashSet<long> shown = [.. slice.Ids];
        int next = slice.Offset + shown.Count;
        return new AgentSubtasks(
            slice.Sections.Select(section => new AgentSection(
                section.Id,
                section.Name,
                section.Tasks.Where(row => shown.Contains(row.Id)).Select(row => AgentTaskRow.From(row, new AgentListedTaskReadout(AgentTaskPlaceReadout.NONE, given[row.Id]))).ToList(),
                section.Tasks.Count)).ToList(),
            next < total ? next.ToString(CultureInfo.InvariantCulture) : null,
            total);
    }
}
