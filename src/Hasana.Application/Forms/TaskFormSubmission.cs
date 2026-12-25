namespace Hasana.Application.Forms;

/// <summary>The answers sent through a Form filled in on a task that the Form's team is assigned.</summary>
public sealed class TaskFormSubmission
{
    public long TaskId { get; set; }

    public FormSubmission Answers { get; set; } = new();

    /// <summary>The id of the person of the team to suggest as assignee; null for nobody.</summary>
    public long? PersonId { get; set; }

    /// <summary>Whether the sender knows that more people can read the task afterwards.</summary>
    public bool HasConfirmedReaders { get; set; }
}
