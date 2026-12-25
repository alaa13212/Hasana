using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;

namespace Hasana.Application.PrivateNotes;

/// <summary>What writing a Private note asks: the note and its new text.</summary>
public sealed class PrivateNoteTextForm
{
    public long NoteId { get; set; }

    /// <summary>The new text as Markdown.</summary>
    [MaxTextLength(Refusal.PrivateNoteTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Which of its editor's saves this is; one taken before, or older than one taken, changes nothing.</summary>
    public SaveTurn Turn { get; set; } = new();
}
