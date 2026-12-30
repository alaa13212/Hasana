using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent changing the dependencies of a task asks: the links to take away, done first, and those to add or to change the type of.</summary>
public sealed record AgentDependencyChange(
    [property: Description("The task whose dependencies change.")]
    long TaskId,
    [property: Description("Links to add, or to give another type, at most 30.")]
    IReadOnlyList<AgentDependencyLink>? Add = null,
    [property: Description("Links to take away first, at most 30.")]
    IReadOnlyList<AgentDependencyLink>? Remove = null);
