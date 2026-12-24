using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>Something a typed name may mean, with what orders it among the others.</summary>
internal sealed record RankedMention
{
    public required MentionLink Link { get; init; }

    public required string Name { get; init; }

    public required MentionMatch Match { get; init; }

    public bool IsClosed { get; init; }

    public bool IsHere { get; init; }

    /// <summary><paramref name="found" /> in the order the menu lists them.</summary>
    public static IEnumerable<RankedMention> InOrder(IEnumerable<RankedMention> found) => found
        .OrderBy(item => item.Match != MentionMatch.Number)
        .ThenBy(item => item.IsClosed)
        .ThenBy(item => item.Match)
        .ThenBy(item => item.Link.Kind != MentionKind.Person)
        .ThenBy(item => !item.IsHere)
        .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(item => item.Link.Id);
}
