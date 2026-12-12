namespace Hasana.Application.Tasks;

/// <summary>
///     What moving a task within a project asks: the task, the project, the section it goes to and the neighbour it takes its
///     place beside there.
/// </summary>
public sealed class MoveTaskForm
{
    public long TaskId { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes to; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>
    ///     The id of another task of the section, which the moved task lands before. With none, a task keeps its place in its own
    ///     section and goes last in another.
    /// </summary>
    public long? NeighbourId { get; set; }

    /// <summary>Whether the task lands after the neighbour instead of before it.</summary>
    public bool IsAfterNeighbour { get; set; }
}
