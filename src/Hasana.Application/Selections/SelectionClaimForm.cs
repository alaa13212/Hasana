namespace Hasana.Application.Selections;

/// <summary>What claiming a Selection of Intake items asks: its tasks and the Due date they all get.</summary>
public sealed class SelectionClaimForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>The Due date; null gives each task the one it gets when it is claimed with none named, which an agent may not leave to it.</summary>
    public DateOnly? DueDate { get; set; }
}
