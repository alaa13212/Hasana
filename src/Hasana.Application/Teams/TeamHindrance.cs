namespace Hasana.Application.Teams;

/// <summary>Things of one kind that keep a team from being deleted or retired.</summary>
/// <param name="Count">How many there are, those the caller may not read included.</param>
/// <param name="Named">The first <see cref="MAX_NAMED" /> of those the caller may read, by name.</param>
public sealed record TeamHindrance(TeamHindranceKind Kind, int Count, IReadOnlyList<TeamHindranceItem> Named)
{
    /// <summary>The most things of one kind that are named.</summary>
    public const int MAX_NAMED = 10;

    /// <summary>How many there are besides the named ones.</summary>
    public int MoreCount => Count - Named.Count;

    /// <summary>That there is nothing of <paramref name="kind" />.</summary>
    public static TeamHindrance None(TeamHindranceKind kind) => new(kind, 0, []);

    /// <summary>That things of <paramref name="kind" /> were <paramref name="found" />: how many, and the first of those the caller may read.</summary>
    public static TeamHindrance Of(TeamHindranceKind kind, (int Count, IEnumerable<TeamHindranceItem> Named) found) => new(kind, found.Count, found.Named.ToList());
}
