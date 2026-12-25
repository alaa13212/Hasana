using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;

namespace Hasana.Application.Selections;

/// <summary>What returning a Selection to its tasks' Intakes asks: the tasks and one note for all.</summary>
public sealed class SelectionReturnForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    [NotBlank(Refusal.MissingNote)]
    [MaxTextLength(Refusal.NoteTooLong, ReturnTaskForm.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;
}
