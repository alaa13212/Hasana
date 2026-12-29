using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A deliverable of a task's review, how it stands, its current round and what is attached to it, with its kind and link, and the verdicts of every round.</summary>
/// <param name="Revision">How often the attachments of its current round changed.</param>
/// <param name="CanAnswer">Whether the current round waits for a verdict of the agent's person.</param>
public sealed record AgentDeliverable(long Id, string Name, ReviewOutcome Outcome, int? Round, int Revision, bool CanAnswer, bool CanAttach, IReadOnlyList<AgentAttachment> Attachments, IReadOnlyList<AgentVerdict> Verdicts, string? Kind = null, string? Link = null)
{
    /// <summary>What <paramref name="deliverable" /> shows, with <paramref name="verdicts" />.</summary>
    public static AgentDeliverable From(DeliverableView deliverable, IReadOnlyList<AgentVerdict> verdicts)
    {
        ReviewRoundView? round = deliverable.Rounds.MaxBy(candidate => candidate.Number);
        return new AgentDeliverable(deliverable.Id, deliverable.Name, deliverable.Outcome, round?.Number, round?.Revision ?? 0, deliverable.CanAnswer, deliverable.CanAttach, (round?.Attachments ?? []).Select(AgentAttachment.From).ToList(), verdicts,
            deliverable.Kind is { } kind ? kind.Name.Length > 0 ? kind.Name : kind.Carries.ToString() : null, deliverable.Link.Length == 0 ? null : deliverable.Link);
    }
}
