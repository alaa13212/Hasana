using Hasana.Application.Sections;

namespace Hasana.Application.Selections;

/// <summary>What moving a Selection within a project asks: its tasks in the order they keep, the project and the section they go to.</summary>
public sealed class SelectionMoveForm : ISelectionForm, INeighbourMove
{
    public List<long> TaskIds { get; set; } = [];

    public long ProjectId { get; set; }

    public long? SectionId { get; set; }

    /// <summary>Whether the tasks land one after another where they were dropped; otherwise those not in the section yet go last in it.</summary>
    public bool IsDropped { get; set; }

    /// <summary>The id of the task of the section, not one of the Selection, that dropped tasks land beside; null for none.</summary>
    public long? NeighbourId { get; set; }

    /// <summary>Whether dropped tasks land after the neighbour instead of before it.</summary>
    public bool IsAfterNeighbour { get; set; }
}
