namespace Hasana.Application.Selections;

/// <summary>What moving a Selection on one's own My Tasks asks: its tasks in the order they keep, and the person's own section they go into, null for Recently assigned.</summary>
public sealed class SelectionMyTasksMoveForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    public long? SectionId { get; set; }

    /// <summary>Whether the tasks land one after another where they were dropped; otherwise those not in the section yet go on top of it, as one task does.</summary>
    public bool IsDropped { get; set; }

    /// <summary>The id of the task, not one of the Selection, that dropped tasks land before; null for the end of the section.</summary>
    public long? BeforeTaskId { get; set; }
}
