using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What marking an Expected deliverable Not needed asks: which one and why.</summary>
public sealed class NotNeededForm
{
    public long TaskId { get; set; }

    public long Id { get; set; }

    [NotBlank(Refusal.MissingNotNeededReason)]
    [MaxTextLength(Refusal.NotNeededReasonTooLong, ExpectedDeliverable.MAX_REASON_LENGTH)]
    public string Reason { get; set; } = string.Empty;
}
