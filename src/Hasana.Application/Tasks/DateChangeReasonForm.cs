using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>The reason its maker gives for a change of a Due date already saved.</summary>
public sealed class DateChangeReasonForm
{
    public Guid UndoToken { get; set; }

    /// <summary>An optional preset reason from Organisation settings, or Other.</summary>
    public string? ReasonPreset { get; set; }

    /// <summary>Optional free-text explanation.</summary>
    [MaxTextLength(Refusal.DueDateReasonTooLong, ChangeDatesForm.MAX_REASON_TEXT_LENGTH)]
    public string ReasonText { get; set; } = string.Empty;
}
