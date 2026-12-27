using Hasana.Application.Attachments;
using Hasana.Application.RichText;
using Hasana.Domain.PrivateNotes;

namespace Hasana.Application.PrivateNotes;

/// <summary>A Private note as its keeper reads and writes it.</summary>
/// <param name="Files">The files, those shown in the text among them.</param>
public sealed record PrivateNoteDetail(long Id, string Title, int TitleVersion, SavedDescription Text, IReadOnlyList<AttachmentView> Files)
{
    /// <summary>The detail of <paramref name="note" />, its files and whoever added them loaded, whose text reads as <paramref name="text" />.</summary>
    public static PrivateNoteDetail From(PrivateNote note, SavedDescription text) =>
        new(note.Id, note.Title, note.TitleVersion, text, AttachmentView.ListOf(note.Attachments, _ => true));

    /// <summary>The note with <paramref name="id" /> as it is when just added: empty.</summary>
    public static PrivateNoteDetail Added(long id) => new(id, string.Empty, 0, SavedDescription.UNWRITTEN, []);
}
