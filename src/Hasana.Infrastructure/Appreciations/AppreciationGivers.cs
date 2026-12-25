namespace Hasana.Infrastructure.Appreciations;

/// <summary>Who gave the Appreciations an Inbox item tells of: the names it says, the newest giver's first, and how many others there are.</summary>
internal sealed record AppreciationGivers(IReadOnlyList<string> Names, int Others)
{
    /// <summary>The most givers that are all named.</summary>
    public const int MOST_NAMED = 3;

    /// <summary>How many are named beside a count of the others.</summary>
    private const int NAMED_BESIDE_OTHERS = 2;

    /// <summary>The givers of <paramref name="count" /> Appreciations, of whom <paramref name="newest" /> are the newest <see cref="MOST_NAMED" />.</summary>
    public static AppreciationGivers Of(IReadOnlyList<string> newest, int count) =>
        count > MOST_NAMED ? new AppreciationGivers(newest.Take(NAMED_BESIDE_OTHERS).ToList(), count - NAMED_BESIDE_OTHERS) : new AppreciationGivers(newest, 0);
}
