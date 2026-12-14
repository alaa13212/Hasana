using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;

namespace Hasana.Application.Tasks;

/// <summary>What changing or clearing a task's Due date asks, with an optional preset reason and text.</summary>
public sealed class ChangeDueDateForm
{
    public const int MAX_REASON_TEXT_LENGTH = TaskActivity.MAX_VALUE_LENGTH;

    public long TaskId { get; set; }

    /// <summary>The new Due date, or null to clear it.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>An optional preset reason from Organisation settings, or Other.</summary>
    public string? ReasonPreset { get; set; }

    /// <summary>Optional free-text explanation for the change.</summary>
    [MaxTextLength(Refusal.DueDateReasonTooLong, MAX_REASON_TEXT_LENGTH)]
    public string ReasonText { get; set; } = string.Empty;
}
