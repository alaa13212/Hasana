using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What setting the status of a Selection asks: its tasks and To do, In progress or Done.</summary>
public sealed class SelectionStatusForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    [DefinedValue(Refusal.UnknownStatus)]
    public WorkStatus Status { get; set; }

    /// <summary>Whether the people concerned are told only once <see cref="ITaskUndoService.CloseEachAsync" /> is called or the Undo tokens expire.</summary>
    public bool IsNoticeHeld { get; set; }
}
