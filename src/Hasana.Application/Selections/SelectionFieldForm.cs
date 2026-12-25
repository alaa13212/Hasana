using Hasana.Application.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What setting a Custom field of a Selection asks: its tasks, the field and the value every task gets.</summary>
public sealed class SelectionFieldForm : FieldAnswerFormBase, ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];
}
