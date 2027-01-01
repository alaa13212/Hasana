using System.Globalization;
using System.Text;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Search;

/// <summary>Folds text into the words search stores and looks for: lowercase, Western digits, without Arabic vowel marks, split at every character that is not a letter or a digit, with each Arabic word beside its stems.</summary>
public static class SearchFolding
{
    /// <summary>The most different words one search looks for.</summary>
    public const int MAX_SEARCH_TERMS = 20;

    private const int MIN_ARTICLE_STEM_LENGTH = 2;
    private const int MIN_STEM_LENGTH = 3;
    private const char ARABIC_BLOCK_START = '؀';
    private const char ARABIC_BLOCK_END = 'ۿ';
    private const char VOWEL_MARK_START = '\u064B';
    private const char VOWEL_MARK_END = '\u0652';
    private const char DAGGER_ALIF = '\u0670';
    private const string ARTICLE = "ال";
    private const string TO_THE = "لل";
    private const int MIN_PART_LENGTH = 3;
    private const int MIN_FORM_LENGTH = 4;
    private const int MAX_ENDING_LENGTH = 3;
    private const char LATIN_ACCENTED_START = '\u00C0';
    private const char LATIN_ACCENTED_END = '\u024F';
    private const string CONJUNCTIONS = "وف";
    private const string PREPOSITIONS = "بكل";

    /// <summary>The folded form of <paramref name="texts" /> to store: their words, then the stems of the Arabic words among them.</summary>
    public static string Index(params string?[] texts)
    {
        List<string> words = Words(Fold(string.Join('\n', texts.OfType<string>()))).ToList();
        IEnumerable<string> stems = words.SelectMany(word => Stems(word, true)).Distinct();
        return string.Join(' ', words.Concat(stems));
    }

    /// <summary>The different words of <paramref name="text" />, folded, each with the spellings that count as it.</summary>
    public static IReadOnlyList<SearchTerm> Terms(string? text) =>
        Words(Fold(text ?? string.Empty)).Distinct().Select(word => new SearchTerm([word, .. Stems(word, false)])).ToList();

    /// <summary>The words a search for <paramref name="query" /> looks for: its first different ones, as many as <see cref="MAX_SEARCH_TERMS" />, as <see cref="Terms" /> gives them.</summary>
    public static IReadOnlyList<SearchTerm> SearchTerms(string? query) => Terms(query).Take(MAX_SEARCH_TERMS).ToList();

    /// <summary>
    ///     Where the written <paramref name="text" /> has <paramref name="term" />: the first word that starts with it, else the first that holds it,
    ///     else the first that differs from it only in its ending; null when it has none.
    /// </summary>
    public static Range? Find(string text, SearchTerm term)
    {
        string plain = WithoutAccents(Fold(text));
        string[] variants = term.Variants.Select(WithoutAccents).ToArray();
        List<(Range Place, string Text)> words = WordRanges(plain).Select(word => (word, WithoutVowelMarks(plain[word]))).ToList();
        foreach ((Range place, string word) in words)
        {
            if (variants.Any(variant => word.StartsWith(variant, StringComparison.Ordinal)))
                return place;
        }

        foreach ((Range place, string word) in words)
        {
            if (variants.Any(variant => variant.Length >= MIN_PART_LENGTH && word.Contains(variant, StringComparison.Ordinal)))
                return place;
        }

        int formLength = Math.Max(MIN_FORM_LENGTH, variants[0].Length - MAX_ENDING_LENGTH);
        foreach ((Range place, string word) in words)
        {
            if (word.AsSpan().CommonPrefixLength(variants[0]) >= formLength)
                return place;
        }

        return null;
    }

    /// <summary>
    ///     Where the written <paramref name="text" /> has the letters of <paramref name="terms" />, each in the word <see cref="Find" /> gives, in order and apart:
    ///     the whole word when its letters are joined or differ from those of the term.
    /// </summary>
    public static IReadOnlyList<Range> FindLetters(string text, IReadOnlyList<SearchTerm> terms)
    {
        List<Range> found = [];
        foreach (Range letters in terms.Select(term => FindLetters(text, term)).OfType<Range>().OrderBy(letters => letters.Start.Value))
        {
            if (found.Count > 0 && letters.Start.Value <= found[^1].End.Value)
                found[^1] = found[^1].Start..Math.Max(found[^1].End.Value, letters.End.Value);
            else
                found.Add(letters);
        }

        return found;
    }

    private static Range? FindLetters(string text, SearchTerm term)
    {
        if (Find(text, term) is not { } place)
            return null;

        string word = WithoutAccents(Fold(text[place]));
        string typed = WithoutAccents(term.Variants[0]);
        int start = word.IndexOf(typed, StringComparison.Ordinal);
        if (start < 0 || word.Any(IsArabic))
            return place;

        int end = start + typed.Length;
        while (end < word.Length && !char.IsLetterOrDigit(word[end]))
            end++;

        return (place.Start.Value + start)..(place.Start.Value + end);
    }

    private static bool IsArabic(char character) => character is >= ARABIC_BLOCK_START and <= ARABIC_BLOCK_END;

    /// <summary>The folded <paramref name="text" /> with the accents off its Latin letters, each character in its place.</summary>
    private static string WithoutAccents(string text) =>
        string.Concat(text.Select(character => character is >= LATIN_ACCENTED_START and <= LATIN_ACCENTED_END ? character.ToString().Normalize(NormalizationForm.FormD)[0] : character));

    private static string Fold(string text)
    {
        StringBuilder folded = new(text.ToLowerInvariant());
        for (int index = 0; index < folded.Length; index++)
            folded[index] = folded[index].ToWesternDigit();

        return folded.ToString();
    }

    private static IEnumerable<string> Words(string folded) => WordRanges(folded).Select(word => WithoutVowelMarks(folded[word])).Where(word => word.Length > 0);

    private static string WithoutVowelMarks(string word) => string.Concat(word.Where(character => character is not (>= VOWEL_MARK_START and <= VOWEL_MARK_END or DAGGER_ALIF)));

    private static IEnumerable<Range> WordRanges(string folded)
    {
        int start = 0;
        for (int index = 0; index <= folded.Length; index++)
        {
            if (index < folded.Length && IsInWord(folded[index]))
                continue;

            if (index > start)
                yield return start..index;

            start = index + 1;
        }
    }

    private static bool IsInWord(char character) =>
        char.IsLetterOrDigit(character) || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>
    ///     Every way the Arabic <paramref name="word" /> may be a shorter word with a conjunction, an article or a preposition attached,
    ///     each a word start of its own. A lone ب, ك or ل may belong to the word, so only a stored word is also read without one.
    /// </summary>
    private static IEnumerable<string> Stems(string word, bool isStored)
    {
        if (!IsArabic(word[0]))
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
