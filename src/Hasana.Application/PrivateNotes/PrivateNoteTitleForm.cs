using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.PrivateNotes;

namespace Hasana.Application.PrivateNotes;

/// <summary>What renaming a Private note asks: the note and its new title, which may be empty.</summary>
public sealed class PrivateNoteTitleForm
{
    public long NoteId { get; set; }

    [MaxTextLength(Refusal.PrivateNoteTitleTooLong, PrivateNote.MAX_TITLE_LENGTH)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Which of its editor's saves this is; one taken before, or older than one taken, changes nothing.</summary>
    public SaveTurn Turn { get; set; } = new();
}
