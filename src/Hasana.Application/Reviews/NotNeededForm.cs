using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What marking an Expected deliverable Not needed asks: which one and why.</summary>
public sealed class NotNeededForm
{
    public ExpectedDeliverableKey Expected { get; set; } = new(0, 0);

    [NotBlank(Refusal.MissingNotNeededReason)]
    [MaxTextLength(Refusal.NotNeededReasonTooLong, ExpectedDeliverable.MAX_REASON_LENGTH)]
    public string Reason { get; set; } = string.Empty;
}
