using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.PrivateNotes;

/// <summary>What making a task of a Private note asks: the note, the task's name and its project.</summary>
public sealed class PrivateNoteTaskForm
{
    public long NoteId { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject)]
    public long? ProjectId { get; set; }
}
