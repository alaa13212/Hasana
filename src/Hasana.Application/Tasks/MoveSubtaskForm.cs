namespace Hasana.Application.Tasks;

/// <summary>What moving a subtask asks: the subtask and how many places to move it, negative toward the first.</summary>
public sealed class MoveSubtaskForm
{
    public long SubtaskId { get; set; }

    public int Places { get; set; }
}
