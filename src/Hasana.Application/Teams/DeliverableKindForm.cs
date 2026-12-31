using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>What a lead sets to add or change a deliverable kind.</summary>
public sealed class DeliverableKindForm
{
    public long TeamId { get; set; }

    /// <summary>The kind changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>The kind's name; empty only for a built-in kind, which then keeps Hasana's own name.</summary>
    [MaxTextLength(Refusal.DeliverableKindNameTooLong, DeliverableKind.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>What a new kind carries; a kind that exists keeps what it carries.</summary>
    [DefinedValue(Refusal.UnknownDeliverableKind)]
    public DeliverableCarries Carries { get; set; }

    /// <summary>The website a link must be on, such as figma.com; empty for any.</summary>
    [MaxTextLength(Refusal.InvalidLinkHost, DeliverableKind.MAX_HOST_LENGTH)]
    public string LinkHost { get; set; } = string.Empty;

    [DefinedValue(Refusal.UnknownDeliverableKind)]
    public DeliverableIcon Icon { get; set; }

    /// <summary>Whether a review request and an Expected deliverable offer the kind.</summary>
    public bool IsOffered { get; set; } = true;
}
