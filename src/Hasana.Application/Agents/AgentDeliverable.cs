using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A deliverable of a task's review, how it stands, its current round and what is attached to it, with its kind and link, and the verdicts of every round.</summary>
/// <param name="CanAttach">Whether the agent's person may attach to its waiting round.</param>
public sealed record AgentDeliverable(long Id, string Name, ReviewOutcome Outcome, int? Round, bool CanAttach, IReadOnlyList<AgentAttachment> Attachments, string? Kind = null, string? Link = null)
{
    /// <summary>The verdicts of every round, in the order they were given.</summary>
    public IReadOnlyList<AgentVerdict> Verdicts { get; init; } = [];
}
