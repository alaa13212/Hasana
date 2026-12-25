using System.Linq.Expressions;
using Hasana.Domain.PrivateNotes;

namespace Hasana.Application.PrivateNotes;

/// <summary>A Private note as the list of them names it; the title is empty until one is typed.</summary>
public sealed record PrivateNoteSummary(long Id, string Title)
{
    /// <summary>The summary of a note.</summary>
    public static readonly Expression<Func<PrivateNote, PrivateNoteSummary>> FROM_NOTE = note => new PrivateNoteSummary(note.Id, note.Title);
}
