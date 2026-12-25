using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>
///     An Appreciation as a reader of its task sees it: who gave it and what it plays, and whether the reader gave it. <c>ThankedName</c> is the assignee it
///     thanks, null for none, and <c>IsForReader</c> whether that is the reader.
/// </summary>
public sealed record AppreciationView(long PersonId, string Name, Celebration Celebration, bool IsOwn, string? ThankedName, bool IsForReader)
{
    /// <summary><paramref name="given" /> as the person with <paramref name="readerId" /> sees it.</summary>
    public static AppreciationView From(GivenAppreciation given, long readerId) =>
        new(given.PersonId, given.Name, given.Celebration, given.PersonId == readerId, given.ThankedName, given.ThankedPersonId == readerId);
}
