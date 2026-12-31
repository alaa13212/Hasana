using Hasana.Application.Extensions;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A deliverable of a task's review, how it stands, its current round and what is attached to it, with its kind and its link or the address of its pull request, and the verdicts of every round.</summary>
/// <param name="Revision">How often its attachments, name or link changed during its current round.</param>
/// <param name="CanAnswer">Whether the current round waits for a verdict of the agent's person.</param>
public sealed record AgentDeliverable(long Id, string Name, ReviewOutcome Outcome, int? Round, int Revision, bool CanAnswer, bool CanAttach, IReadOnlyList<AgentAttachment> Attachments, IReadOnlyList<AgentVerdict> Verdicts, string? Kind = null, string? Link = null)
{
    /// <summary>What heads it in the review, which tells it from the others when it has no name: its name, or else its kind or place, numbered.</summary>
    public required string Heading { get; init; }

    /// <summary>What the Author of its current round tells the reviewers; null for nothing.</summary>
    public string? Note { get; init; }

    /// <summary>Whether the agent's person may give another verdict in place of the one they gave on the current round.</summary>
    public bool CanChangeVerdict { get; init; }

    /// <summary>Whether Reject is among its verdicts.</summary>
    public bool IsRejectOffered { get; init; }

    /// <summary>What <paramref name="deliverable" /> shows, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentDeliverable From(DeliverableView deliverable, AgentDeliverableReadout readout)
    {
        ReviewRoundView? round = deliverable.Rounds.MaxBy(candidate => candidate.Number);
        return new AgentDeliverable(deliverable.Id, deliverable.Name, deliverable.Outcome, round?.Number, round?.Revision ?? 0, deliverable.CanAnswer, deliverable.CanAttach, (round?.Attachments ?? []).Select(AgentAttachment.From).ToList(), readout.Verdicts,
            deliverable.Kind?.NameForAgent(), deliverable.PullRequest?.Url ?? (deliverable.Link.Length == 0 ? null : deliverable.Link))
        {
            Heading = readout.Heading.ForAgent(),
            Note = string.IsNullOrEmpty(round?.Note) ? null : round.Note,
            CanChangeVerdict = deliverable.CanChangeVerdict,
            IsRejectOffered = deliverable.Verdicts is not { IsRejectHidden: true },
        };
    }
}
