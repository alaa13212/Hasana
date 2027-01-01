using Hasana.Domain.Search;

namespace Hasana.Server.Client.Extensions;

/// <summary>Looks for the words of a search in the browser, folded as on the server, which also finds other forms of an English word.</summary>
public static class SearchTermExtensions
{
    private const string WORD_START = " ";
    private const int MIN_PART_LENGTH = 3;

    /// <summary>
    ///     Whether every one of <paramref name="terms" /> stands in the text that <see cref="SearchFolding.Index" /> folded into <paramref name="index" />:
    ///     at the start of a word, or anywhere for a word of at least three letters.
    /// </summary>
    public static bool StandIn(this IReadOnlyList<SearchTerm> terms, string index)
    {
        string starts = WORD_START + index;
        return terms.All(term => term.Variants.Any(variant => starts.HoldsWords(variant.Length < MIN_PART_LENGTH ? WORD_START + variant : variant)));
    }
}
