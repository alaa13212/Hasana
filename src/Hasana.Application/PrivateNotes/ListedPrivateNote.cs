using System.Linq.Expressions;
using Hasana.Domain.PrivateNotes;

namespace Hasana.Application.PrivateNotes;

/// <summary>A Private note to list.</summary>
/// <param name="UntitledText">The text of a note without a title; empty for one with a title.</param>
public readonly record struct ListedPrivateNote(long Id, string Title, string UntitledText)
{
    /// <summary>The note as listed.</summary>
    public static readonly Expression<Func<PrivateNote, ListedPrivateNote>> FROM_NOTE = note => new ListedPrivateNote(note.Id, note.Title, note.Title == string.Empty ? note.Description : string.Empty);
}
