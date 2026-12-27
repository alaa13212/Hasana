namespace Hasana.Application.PrivateNotes;

/// <summary>A Private note as the list of them names it; the title is empty until one is typed.</summary>
/// <param name="Excerpt">The start of the text of a note without a title; empty for one with a title.</param>
public sealed record PrivateNoteSummary(long Id, string Title, string Excerpt)
{
    /// <summary>How many characters <see cref="Excerpt" /> has at most.</summary>
    public const int EXCERPT_LENGTH = 60;

    /// <summary>The summary of <paramref name="note" />, whose text starts with <paramref name="excerpt" />.</summary>
    public static PrivateNoteSummary From(ListedPrivateNote note, string excerpt) => new(note.Id, note.Title, excerpt);

    /// <summary>A note still being added, told from the others by <paramref name="id" />, which is below zero.</summary>
    public static PrivateNoteSummary BeingAdded(long id) => new(id, string.Empty, string.Empty);
}
