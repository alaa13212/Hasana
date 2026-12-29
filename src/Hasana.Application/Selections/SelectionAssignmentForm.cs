namespace Hasana.Application.Selections;

/// <summary>What assigning a Selection asks: its tasks and the person, the team, or both to name a person of one of their teams; with neither, nobody.</summary>
public sealed class SelectionAssignmentForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    public long? PersonId { get; set; }

    /// <summary>The id of the team; null leaves it to the person's memberships or, with no person, to the team each task is in.</summary>
    public long? TeamId { get; set; }

    /// <summary>The Due date for those the person gets from an Intake; null gives each the one it gets when it is assigned with none named, which an agent may not leave to it.</summary>
    public DateOnly? DueDate { get; set; }
}
