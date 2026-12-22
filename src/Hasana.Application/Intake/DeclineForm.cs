using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;

namespace Hasana.Application.Intake;

/// <summary>What declining an Intake item asks: the task and why.</summary>
public sealed class DeclineForm
{
    public const int MAX_REASON_LENGTH = TaskActivity.MAX_VALUE_LENGTH;

    public long TaskId { get; set; }

    [NotBlank(Refusal.MissingDeclineReason)]
    [MaxTextLength(Refusal.DeclineReasonTooLong, MAX_REASON_LENGTH)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>Whether the notices wait until the person closes the offer to undo the Decline.</summary>
    public bool IsNoticeHeld { get; set; }
}
