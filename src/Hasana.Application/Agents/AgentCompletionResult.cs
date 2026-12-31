using Hasana.Application.Extensions;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>What <c>set_completed</c> answers.</summary>
/// <param name="CompletedWithMissing">The tasks completed though Expected deliverables were missing; empty when there are none, and after reopening.</param>
public sealed record AgentCompletionResult(IReadOnlyList<AgentTaskMissing> CompletedWithMissing)
{
    /// <summary>The answer when nothing was missing.</summary>
    public static AgentCompletionResult NOTHING_MISSING { get; } = new([]);

    /// <summary>The answer for tasks whose missing Expected deliverables are <paramref name="missing" />, by task id.</summary>
    public static AgentCompletionResult From(ILookup<long, ExpectedDeliverableName> missing) => new(missing.Select(AgentTaskMissing.From).ToList());
}

/// <summary>What the Expected deliverables that a completed task went without go by.</summary>
public sealed record AgentTaskMissing(long TaskId, IReadOnlyList<string> Missing)
{
    /// <summary>The names <paramref name="missing" /> of the task that keys them.</summary>
    public static AgentTaskMissing From(IGrouping<long, ExpectedDeliverableName> missing) => new(missing.Key, missing.Select(name => name.ForAgent()).ToList());
}
