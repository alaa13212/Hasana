using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent changing the Expected deliverables of a task asks: those to add or change, done first, then those to take off.</summary>
public sealed record AgentExpectedChange(
    [property: Description("The task whose expected deliverables change.")]
    long TaskId,
    [property: Description("Those to add, without an id, and those to change, by their id, at most 20.")]
    IReadOnlyList<AgentExpectedEdit>? Items = null,
    [property: Description("The ids of those to take off the list afterwards, at most 20.")]
    IReadOnlyList<long>? RemoveIds = null);
