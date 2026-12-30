using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent creating subtasks asks: the names in the order sent, and where they go among the others, last by default.</summary>
public sealed record NewAgentSubtasks(
    [property: Description("The task to add them under.")]
    long ParentId,
    [property: Description("Their names in order, at most 100.")]
    IReadOnlyList<string> Names,
    [property: Description("The section among the subtasks they go in.")]
    long? SectionId = null,
    [property: Description("Where they go in the section; last when left out.")]
    AgentPlace? Place = null);
