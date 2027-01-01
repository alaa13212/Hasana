using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Search;

namespace Hasana.Infrastructure.Mentions;

/// <summary>The words typed to find an item by name, as written and as search looks for them.</summary>
internal sealed record MentionWords(string Typed, IReadOnlyList<SearchTerm> Terms)
{
    private const char NUMBER_SIGN = '#';
    private const string WORD_START = " ";

    /// <summary>The number of the task the words name, such as 118 or #118, in any digits; null for other words.</summary>
    public long? Number { get; } =
        long.TryParse(string.Concat(Typed.TrimStart(NUMBER_SIGN).Select(letter => letter.ToWesternDigit())), NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    /// <summary>The words as the search text of an item they are the whole name of.</summary>
    public string Folded { get; } = SearchFolding.Index(Typed);

    /// <summary>Whether the words ask for a task by its number, as #118 does.</summary>
    public bool IsNumbered => Typed.StartsWith(NUMBER_SIGN);

    /// <summary>How well the name of <paramref name="found" /> matches the words, leaving aside what else search finds it by, such as an email.</summary>
    public NameMatch MatchOf<T>(RankedCandidate<T> found) where T : NamedCandidate
    {
        if (found.Match is not (NameMatch.Start or NameMatch.Word))
            return found.Match;

        string name = SearchFolding.Index(found.Item.Name);
        if (found.Match == NameMatch.Start && name == Folded)
            return NameMatch.Whole;

        string typed = WORD_START + string.Join(WORD_START, Terms.Select(term => term.Variants[0]));
        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(WORD_START + name, typed, CompareOptions.IgnoreNonSpace) < 0 ? NameMatch.Part : found.Match;
    }
}
