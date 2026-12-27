using Hasana.Application.PrivateNotes;

namespace Hasana.Application.RichText;

/// <summary>A description as it was saved: the Markdown to edit, with names looked up for the caller, the HTML to read, and which writing of it this is.</summary>
public sealed record SavedDescription(string Description, string DescriptionHtml, int Version)
{
    /// <summary>What an editor holds before any text was read, older than every saved one.</summary>
    public static readonly SavedDescription NONE = new(string.Empty, string.Empty, -1);

    /// <summary>The description of something just added, which nobody wrote yet.</summary>
    public static readonly SavedDescription UNWRITTEN = new(string.Empty, string.Empty, 0);

    /// <summary>Whether this was written after the save it answers, which was taken before and is sent again.</summary>
    public bool IsNewer { get; init; }

    /// <summary>The description of <paramref name="item" />.</summary>
    public static SavedDescription From(IDescribedItem item) => new(item.Description, item.DescriptionHtml, item.DescriptionVersion);

    /// <summary>The title of <paramref name="note" />, which has no HTML.</summary>
    public static SavedDescription TitleOf(PrivateNoteDetail note) => new(note.Title, string.Empty, note.TitleVersion);

    /// <summary>The same text, told apart as written after the save it answers or not.</summary>
    public SavedDescription As(bool isNewer) => this with { IsNewer = isNewer };
}
