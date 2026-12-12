using Hasana.Application.Sections;

namespace Hasana.Application.Tasks;

/// <summary>
///     What moving a task within a project asks: the task, the project, the section it goes to and the neighbour it takes its
///     place beside there.
/// </summary>
public sealed class MoveTaskForm : INeighbourMove
{
    public long TaskId { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes to; null for no section.</summary>
    public long? SectionId { get; set; }

    public long? NeighbourId { get; set; }

    public bool IsAfterNeighbour { get; set; }
}
