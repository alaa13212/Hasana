using Hasana.Application.Sections;

namespace Hasana.Application.Tasks;

/// <summary>What moving a subtask asks: the subtask, the section it goes to and the neighbour it takes its place beside there.</summary>
public sealed class MoveSubtaskForm : INeighbourMove
{
    public long SubtaskId { get; set; }

    public long? SectionId { get; set; }

    public long? NeighbourId { get; set; }

    public bool IsAfterNeighbour { get; set; }
}
