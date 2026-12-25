namespace Hasana.Application.Selections;

/// <summary>What putting a tag on a Selection, or taking it off, asks: its tasks and the tag.</summary>
public sealed class SelectionTagForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    public long TagId { get; set; }
}
