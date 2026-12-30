using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;

namespace Hasana.Application.Selections;

/// <summary>What declining a Selection of Intake items asks: its tasks and one reason for all.</summary>
public sealed class SelectionDeclineForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    [NotBlank(Refusal.MissingDeclineReason)]
    [MaxTextLength(Refusal.DeclineReasonTooLong, DeclineForm.MAX_REASON_LENGTH)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>Whether the people concerned are told only once <see cref="ITaskUndoService.CloseEachAsync" /> is called or the Undo tokens expire.</summary>
    public bool IsNoticeHeld { get; set; }
}
