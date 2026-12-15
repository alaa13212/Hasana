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

    public long? SectionId { get; set; }

    public long? NeighbourId { get; set; }

    public bool IsAfterNeighbour { get; set; }
}
