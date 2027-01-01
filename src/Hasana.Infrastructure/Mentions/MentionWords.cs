using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Search;

namespace Hasana.Infrastructure.Mentions;

/// <summary>The words typed to find an item by name, as written and as search looks for them.</summary>
internal sealed record MentionWords(string Typed, IReadOnlyList<SearchTerm> Terms)
{
    private const char NUMBER_SIGN = '#';

    /// <summary>The number of the task the words name, such as 118 or #118, in any digits; null for other words.</summary>
    public long? Number { get; } =
        long.TryParse(string.Concat(Typed.TrimStart(NUMBER_SIGN).Select(letter => letter.ToWesternDigit())), NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    /// <summary>The words as the search text of an item they are the whole name of.</summary>
    public string Folded { get; } = SearchFolding.Index(Typed);

    /// <summary>Whether the words ask for a task by its number, as #118 does.</summary>
    public bool IsNumbered => Typed.StartsWith(NUMBER_SIGN);

    /// <summary>How well <paramref name="found" /> matches the words, its whole name also where search finds it by more than its name.</summary>
    public NameMatch MatchOf<T>(RankedCandidate<T> found) where T : NamedCandidate =>
        found.Match == NameMatch.Start && SearchFolding.Index(found.Item.Name) == Folded ? NameMatch.Whole : found.Match;
}
