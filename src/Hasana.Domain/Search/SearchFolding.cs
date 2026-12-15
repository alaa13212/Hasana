using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Hasana.Domain.Search;

/// <summary>Folds text the same way before it is indexed and when it is searched for, so that spellings which mean one thing match.</summary>
public static class SearchFolding
{
    private const int MAX_TERMS = 8;
    private const int MAX_TERM_LENGTH = 64;
    private const int MIN_STEM_LENGTH = 3;
    private const int ARABIC_INDIC_ZERO = 0x0660;
    private const int EASTERN_ARABIC_INDIC_ZERO = 0x06F0;
    private const int DIGIT_COUNT = 10;
    private const char ARABIC_BLOCK_START = '\u0600';
    private const char ARABIC_BLOCK_END = '\u06FF';
    private const string ARTICLE = "ال";
    private const string TO_THE = "لل";
    private const string CONJUNCTIONS = "وف";
    private const string PREPOSITIONS = "بكل";

    private static readonly TimeSpan MATCH_TIMEOUT = TimeSpan.FromSeconds(1);

    private static readonly Regex HASANA_LINKS = new(@"!?\[(?:[^\]\\]|\\.)*\]\(\s*<?hasana:[^)]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MATCH_TIMEOUT);

    /// <summary>The folded form of <paramref name="texts" /> to store: the text with its mentions and inline attachments taken out, then each Arabic word that has attached prefixes once more without them.</summary>
    public static string Index(params string?[] texts)
    {
        string folded = Fold(string.Join('\n', texts.OfType<string>()));
        List<string> stems = Words(folded).Select(Stem).Where(stem => stem is not null).Select(stem => stem!).Distinct().ToList();
        return stems.Count == 0 ? folded : $"{folded}\n{string.Join(' ', stems)}";
    }

    /// <summary>The words a person typed, folded, at most a few of them and none of them long; each with the spellings that count as it.</summary>
    public static IReadOnlyList<SearchTerm> Terms(string? query) =>
        Words(Fold(query ?? string.Empty)).Distinct().Take(MAX_TERMS).Select(word => word.Length > MAX_TERM_LENGTH ? word[..MAX_TERM_LENGTH] : word)
            .Select(word => new SearchTerm(Stem(word) is { } stem ? [word, stem] : [word])).ToList();

    private static string Fold(string text)
    {
        StringBuilder folded = new(HASANA_LINKS.Replace(text, " ").ToLowerInvariant());
        for (int index = 0; index < folded.Length; index++)
            folded[index] = FoldDigit(folded[index]);

        return folded.ToString();
    }

    private static char FoldDigit(char character) => character switch
    {
        >= (char)ARABIC_INDIC_ZERO and < (char)(ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - ARABIC_INDIC_ZERO)),
        >= (char)EASTERN_ARABIC_INDIC_ZERO and < (char)(EASTERN_ARABIC_INDIC_ZERO + DIGIT_COUNT) => (char)('0' + (character - EASTERN_ARABIC_INDIC_ZERO)),
        _ => character,
    };

    private static IEnumerable<string> Words(string folded)
    {
        StringBuilder word = new();
        foreach (char character in folded.Append(' '))
        {
            if (char.IsLetterOrDigit(character) || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                word.Append(character);
                continue;
            }

            if (word.Length > 0)
                yield return word.ToString();

            word.Clear();
        }
    }

    /// <summary>The Arabic word without the conjunction, preposition and article attached to it; null when it has none to take off or too little would be left.</summary>
    private static string? Stem(string word)
    {
        if (word[0] is < ARABIC_BLOCK_START or > ARABIC_BLOCK_END)
            return null;

        string rest = CONJUNCTIONS.Contains(word[0]) ? word[1..] : word;
        if (rest.StartsWith(TO_THE, StringComparison.Ordinal))
            rest = rest[TO_THE.Length..];
        else if (rest.Length > 0 && PREPOSITIONS.Contains(rest[0]) && rest[1..].StartsWith(ARTICLE, StringComparison.Ordinal))
            rest = rest[(1 + ARTICLE.Length)..];
        else if (rest.StartsWith(ARTICLE, StringComparison.Ordinal))
            rest = rest[ARTICLE.Length..];
        else if (rest.Length > 0 && PREPOSITIONS.Contains(rest[0]))
            rest = rest[1..];

        return rest.Length >= MIN_STEM_LENGTH && rest != word ? rest : null;
    }
}
