using Hasana.Application.Extensions;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An Expected deliverable of a task as an agent reads it: what is asked for, where it stands and what the agent's person may do with it now.</summary>
/// <param name="Name">What it goes by: its own name, or that of its kind.</param>
/// <param name="Carries">What its kind carries; null for one without a kind, which is handed over with nothing.</param>
public sealed record AgentExpectedDeliverable(long Id, string Name, ExpectedState State, string? Kind, DeliverableCarries? Carries, string? Note)
{
    public long? KindId { get; init; }

    /// <summary>The host its link must be on; null for any.</summary>
    public string? LinkHost { get; init; }

    /// <summary>Who is named to approve it; null for nobody.</summary>
    public AgentExpectedApprover? Approver { get; init; }

    /// <summary>The person or team who would approve it now, whom a request that names nobody asks unless they make it themselves; null for nobody, and for one who cannot be worked out.</summary>
    public AgentExpectedApprover? ApproverNow { get; init; }

    /// <summary>Why it is Not needed; null while it is needed.</summary>
    public string? NotNeededReason { get; init; }

    /// <summary>The id of the deliverable of the task's review that says where it stands; null for none.</summary>
    public long? DeliverableId { get; init; }

    /// <summary>The link it was handed over as; null for none.</summary>
    public string? Link { get; init; }

    /// <summary>The attachments it was handed over as.</summary>
    public IReadOnlyList<AgentAttachment> Attachments { get; init; } = [];

    /// <summary>Whether the agent's person may change or remove it.</summary>
    public bool CanChange { get; init; }

    /// <summary>Whether they may hand it over without an approval.</summary>
    public bool CanHandOver { get; init; }

    /// <summary>Whether they may ask for its approval, the first time or again.</summary>
    public bool CanRequestApproval { get; init; }

    public bool CanTakeBack { get; init; }

    public bool CanMarkNotNeeded { get; init; }

    public bool CanPutBack { get; init; }

    /// <summary>What <paramref name="item" /> shows, whose Deliverable, if any, is in <paramref name="review" />.</summary>
    public static AgentExpectedDeliverable From(ExpectedDeliverableView item, WorkReviewView? review) =>
        new(item.Id, item.GoesBy.ForAgent(), item.State, item.Kind?.NameForAgent(), item.Kind?.Carries, item.Note.Length == 0 ? null : item.Note)
        {
            KindId = item.Kind?.Id,
            LinkHost = item.Kind is { LinkHost.Length: > 0 } kind ? kind.LinkHost : null,
            Approver = AgentExpectedApprover.From(item.Approver),
            ApproverNow = AgentExpectedApprover.From(item.ApproverNow),
            NotNeededReason = item.NotNeededReason.Length == 0 ? null : item.NotNeededReason,
            DeliverableId = item.DeliverableId,
            Link = item.HandedOver.Link.Length == 0 ? null : item.HandedOver.Link,
            Attachments = item.HandedOver.Attachments.Select(AgentAttachment.From).ToList(),
            CanChange = item.Rights.CanChange,
            CanHandOver = item.Rights.CanHandOver,
            CanRequestApproval = item.Rights.CanAsk || (item.State == ExpectedState.SentBack && (item.Rights.CanMarkNotNeeded || review?.Deliverables.Any(deliverable => deliverable.Id == item.DeliverableId && deliverable.CanResubmit) == true)),
            CanTakeBack = item.Rights.CanTakeBack,
            CanMarkNotNeeded = item.Rights.CanMarkNotNeeded,
            CanPutBack = item.Rights.CanPutBack,
        };
}
