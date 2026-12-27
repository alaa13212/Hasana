namespace Hasana.Domain.Search;

/// <summary>One word of a search, as the spellings that count as it: the word itself and, for Arabic, the word without its attached prefixes.</summary>
public sealed record SearchTerm(IReadOnlyList<string> Variants)
{
    private const int MIN_SWAPPED_LENGTH = 4;
    private const int MAX_SWAPPED_LENGTH = 24;

    /// <summary>The word with each pair of neighbouring letters swapped, as spellings of one term; null for a word too short or too long for that, or of one letter.</summary>
    public SearchTerm? Swapped()
    {
        string word = Variants[0];
        if (word.Length is < MIN_SWAPPED_LENGTH or > MAX_SWAPPED_LENGTH)
            return null;

        List<string> swapped = Enumerable.Range(0, word.Length - 1).Where(place => word[place] != word[place + 1])
            .Select(place => $"{word[..place]}{word[place + 1]}{word[place]}{word[(place + 2)..]}")
            .ToList();
        return swapped.Count == 0 ? null : new SearchTerm(swapped);
    }
}
