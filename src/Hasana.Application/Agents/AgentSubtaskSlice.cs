using Hasana.Application.Sections;

namespace Hasana.Application.Agents;

/// <summary>One page of the subtasks in <paramref name="Sections" />: those after the first <paramref name="Offset" />.</summary>
public readonly record struct AgentSubtaskSlice(IReadOnlyList<SectionView> Sections, int Offset)
{
    /// <summary>The ids of the subtasks on the page.</summary>
    public long[] Ids => Sections.SelectMany(section => section.Tasks).Skip(Offset).Take(AgentPage<AgentTaskRow>.SIZE).Select(row => row.Id).ToArray();
}
