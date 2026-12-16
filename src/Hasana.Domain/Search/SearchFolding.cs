using System.Globalization;
using System.Text;

namespace Hasana.Domain.Search;

/// <summary>Folds text into the words search stores and looks for: lowercase, Western digits, split at every character that is not a letter or a digit, with each Arabic word beside its stems.</summary>
public static class SearchFolding
{
    private const int MIN_ARTICLE_STEM_LENGTH = 2;
    private const int MIN_STEM_LENGTH = 3;
    private const int ARABIC_INDIC_ZERO = 0x0660;
    private const int EASTERN_ARABIC_INDIC_ZERO = 0x06F0;
    private const int DIGIT_COUNT = 10;
    private const char ARABIC_BLOCK_START = '؀';
    private const char ARABIC_BLOCK_END = 'ۿ';
    private const string ARTICLE = "ال";
    private const string TO_THE = "لل";
    private const string CONJUNCTIONS = "وف";
    private const string PREPOSITIONS = "بكل";

    /// <summary>The folded form of <paramref name="texts" /> to store: their words, then the stems of the Arabic words among them.</summary>
    public static string Index(params string?[] texts)
    {
        List<string> words = Words(Fold(string.Join('\n', texts.OfType<string>()))).ToList();
        IEnumerable<string> stems = words.SelectMany(word => Stems(word, true)).Distinct();
        return string.Join(' ', words.Concat(stems));
    }

    /// <summary>The words a person typed, folded, each with the spellings that count as it.</summary>
    public static IReadOnlyList<SearchTerm> Terms(string? query) =>
        Words(Fold(query ?? string.Empty)).Distinct().Select(word => new SearchTerm([word, .. Stems(word, false)])).ToList();

    private static string Fold(string text)
    {
        StringBuilder folded = new(text.ToLowerInvariant());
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

    /// <summary>
    ///     Every way the Arabic <paramref name="word" /> may be a shorter word with a conjunction, an article or a preposition attached,
    ///     each a word start of its own. A lone ب, ك or ل may belong to the word, so only a stored word is also read without one; a typed
    ///     word is not, so that it finds no word it only ends like.
    /// </summary>
    private static IEnumerable<string> Stems(string word, bool isStored)
    {
        if (word[0] is < ARABIC_BLOCK_START or > ARABIC_BLOCK_END)
            return [];

        List<string> bases = [word];
        if (CONJUNCTIONS.Contains(word[0]) && word.Length - 1 >= MIN_STEM_LENGTH)
            bases.Add(word[1..]);

        HashSet<string> stems = new(bases.Skip(1));
        foreach (string text in bases)
            stems.UnionWith(WithoutAttached(text, isStored));

        stems.Remove(word);
        return stems;
    }

    private static IEnumerable<string> WithoutAttached(string text, bool isStored)
    {
        if (text.StartsWith(ARTICLE, StringComparison.Ordinal) && text.Length - ARTICLE.Length >= MIN_ARTICLE_STEM_LENGTH)
            yield return text[ARTICLE.Length..];

        if (text.StartsWith(TO_THE, StringComparison.Ordinal))
        {
            if (text.Length - TO_THE.Length >= MIN_ARTICLE_STEM_LENGTH)
                yield return text[TO_THE.Length..];

            if (text.Length - 1 >= MIN_STEM_LENGTH)
                yield return text[1..];
        }

        if (text.Length > 1 && PREPOSITIONS.Contains(text[0]) && text[1..].StartsWith(ARTICLE, StringComparison.Ordinal) && text.Length - 1 - ARTICLE.Length >= MIN_ARTICLE_STEM_LENGTH)
            yield return text[(1 + ARTICLE.Length)..];

        if (isStored && PREPOSITIONS.Contains(text[0]) && text.Length - 1 >= MIN_STEM_LENGTH)
            yield return text[1..];
    }
}
