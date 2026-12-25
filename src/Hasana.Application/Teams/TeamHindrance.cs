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
}
