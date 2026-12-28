using Hasana.Application.Palette;
using Hasana.Domain.Search;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Palette;

/// <summary>Finds entries of the Command palette by typed words, in the browser alone.</summary>
public static class PaletteMatch
{
    private const string WORD_START = " ";
    private const int MIN_PART_LENGTH = 3;

    /// <summary>Those of <paramref name="entries" /> with every word a search for <paramref name="text" /> looks for in one of their names, the best match first and no more than a group holds.</summary>
    public static IReadOnlyList<PaletteEntry> Matching(IEnumerable<PaletteEntry> entries, string text)
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(text);
        if (terms.Count == 0)
            return [];

        return entries.Select(entry => (Entry: entry, Rank: entry.Names.Min(name => RankOf(name, terms))))
            .Where(found => found.Rank < Rank.None).OrderBy(found => found.Rank).Select(found => found.Entry).Take(PaletteForm.MAX_COUNT).ToList();
    }

    private static Rank RankOf(string name, IReadOnlyList<SearchTerm> terms)
    {
        string typed = WordsOf(terms);
        string words = WordsOf(SearchFolding.Terms(name));
        if (words.StartsWithWords(typed))
            return words.Length == typed.Length ? Rank.Whole : Rank.Start;

        string starts = WORD_START + SearchFolding.Index(name);
        if (terms.All(term => term.Variants.Any(variant => starts.HoldsWords(WORD_START + variant))))
            return Rank.Word;

        return terms.All(term => term.Variants.Any(variant => starts.HoldsWords(variant.Length < MIN_PART_LENGTH ? WORD_START + variant : variant))) ? Rank.Part : Rank.None;
    }

    private static string WordsOf(IEnumerable<SearchTerm> terms) => string.Join(WORD_START, terms.Select(term => term.Variants[0]));

    /// <summary>How well a name matches, the best first.</summary>
    private enum Rank
    {
        Whole,

        Start,

        Word,

        Part,

        None,
    }
}
