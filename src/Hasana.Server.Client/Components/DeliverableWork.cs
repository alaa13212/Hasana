using Hasana.Application.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>What the review of a task keeps about one of its Deliverables while the person works on it.</summary>
public sealed class DeliverableWork
{
    /// <summary>Whether the person could answer or change their verdict since the task opened, whose words may be kept only as their form goes.</summary>
    public bool HasBeenAnswerable { get; set; }

    /// <summary>Whether the person could attach to its round since the task opened.</summary>
    public bool HasBeenAttachable { get; set; }

    /// <summary>Whether the person is choosing another verdict.</summary>
    public bool IsChangingVerdict { get; set; }

    /// <summary>Whom the person may route it to.</summary>
    public IReadOnlyList<AskedParty> RouteParties { get; set; } = [];

    /// <summary>Whom the person may pass their review on to.</summary>
    public IReadOnlyList<AskedParty> HandParties { get; set; } = [];

    /// <summary>What the person writes to ask about it again; null until its form shows.</summary>
    public ResubmitForm? Resubmission { get; set; }

    /// <summary>What the person writes to decline its review.</summary>
    public DeclineReviewForm Declining { get; } = new();
}
