using Hasana.Application.Validation;

namespace Hasana.Application.PrivateNotes;

/// <summary>What writing a Private note asks: the note and its new text.</summary>
public sealed class PrivateNoteTextForm : DescriptionFormBase
{
    public long NoteId { get; set; }
}
