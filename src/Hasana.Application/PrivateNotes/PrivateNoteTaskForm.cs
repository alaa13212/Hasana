using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.PrivateNotes;

/// <summary>What making a task of a Private note asks: the note, the task's name, its project and, if it has them from the start, its assignee and Due date.</summary>
public sealed class PrivateNoteTaskForm
{
    public long NoteId { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject)]
    public long? ProjectId { get; set; }

    /// <summary>The id of the person of the owning team the task is assigned to; null for the caller where they may assign themselves.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The Due date of the task; null for none.</summary>
    public DateOnly? DueDate { get; set; }
}
