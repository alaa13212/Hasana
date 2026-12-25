namespace Hasana.Domain.Names;

/// <summary>The names one line of words says, and how many <paramref name="Others" /> it only counts.</summary>
public sealed record NamesAndOthers(IReadOnlyList<string> Names, int Others)
{
    /// <summary>The most names that are said without a count.</summary>
    public const int MOST_NAMED = 3;

    /// <summary>How many names are said beside a count of the others.</summary>
    private const int NAMED_BESIDE_OTHERS = 2;

    /// <summary>All of <paramref name="count" /> names up to <see cref="MOST_NAMED" />, else the first two and a count; <paramref name="first" /> holds the first <see cref="MOST_NAMED" /> of them or more.</summary>
    public static NamesAndOthers UpToThree(IReadOnlyList<string> first, int count) => count > MOST_NAMED ? FirstTwoOf(first, count) : new NamesAndOthers(first, 0);

    /// <summary>All of <paramref name="names" /> up to two, else the first two and a count.</summary>
    public static NamesAndOthers UpToTwo(IReadOnlyList<string> names) => names.Count > NAMED_BESIDE_OTHERS ? FirstTwoOf(names, names.Count) : new NamesAndOthers(names, 0);

    private static NamesAndOthers FirstTwoOf(IReadOnlyList<string> names, int count) => new(names.Take(NAMED_BESIDE_OTHERS).ToList(), count - NAMED_BESIDE_OTHERS);
}
