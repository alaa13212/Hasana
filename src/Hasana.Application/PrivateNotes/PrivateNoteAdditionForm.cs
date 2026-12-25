using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.PrivateNotes;

/// <summary>What adding to the end of a Private note asks: the note and what is added.</summary>
public sealed class PrivateNoteAdditionForm
{
    public long NoteId { get; set; }

    /// <summary>What is added, as Markdown.</summary>
    [MaxTextLength(Refusal.PrivateNoteTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Markdown { get; set; } = string.Empty;
}
