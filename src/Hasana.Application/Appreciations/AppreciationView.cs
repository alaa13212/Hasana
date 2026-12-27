using Hasana.Application.People;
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

    /// <summary>The Appreciation <paramref name="giver" /> is giving, which plays <paramref name="celebration" /> and thanks nobody by name.</summary>
    public static AppreciationView BeingGiven(PersonSummary giver, Celebration celebration) => new(giver.Id, giver.Name, celebration, IsOwn: true, ThankedName: null, IsForReader: false);

    /// <summary>The Appreciation thanking the assignee called <paramref name="name" />; nobody for null.</summary>
    public AppreciationView Thanking(string? name) => this with { ThankedName = name };

    /// <summary>The Appreciation playing <paramref name="celebration" /> instead.</summary>
    public AppreciationView Playing(Celebration celebration) => this with { Celebration = celebration };
}
