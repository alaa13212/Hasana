using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What asking for approval again asks: the task and which of its deliverables, with the link it now carries if changed.</summary>
public sealed class ResubmitForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The link the next round carries; null keeps the one the deliverable has.</summary>
    [MaxTextLength(Refusal.InvalidDeliverableLink, DeliverableLink.MAX_LENGTH)]
    public string? Link { get; set; }
}
