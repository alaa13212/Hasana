using Hasana.Application.Positions;

namespace Hasana.Application.Tasks;

/// <summary>What reordering a project's list asks: the field and how many places down the list it moves, or up when negative.</summary>
public sealed class MoveCustomFieldForm : MoveByPlacesFormBase
{
    public long FieldId { get; set; }
}
