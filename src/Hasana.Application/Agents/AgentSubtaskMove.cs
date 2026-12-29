using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent moving a subtask asks: the subtask, its section and its place there.</summary>
/// <param name="SectionId">The section among the parent's subtasks it goes to; none for no section.</param>
/// <param name="Place">Where it goes among the others of the section; last by default.</param>
public sealed record AgentSubtaskMove(
    [property: Description("The subtask to move.")]
    long SubtaskId,
    [property: Description("The section among the subtasks it goes to; none for no section.")]
    long? SectionId = null,
    [property: Description("Where it goes in the section; last when left out.")]
    AgentPlace? Place = null);
