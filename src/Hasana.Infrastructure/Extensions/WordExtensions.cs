namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the words of a text.</summary>
internal static class WordExtensions
{
    /// <summary>The words of <paramref name="text" /> in order, the parts between its spaces.</summary>
    public static string[] Words(this string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The words <paramref name="text" /> has more often than <paramref name="next" />.</summary>
    public static IReadOnlySet<string> WordsRarerIn(this string text, string next)
    {
        Dictionary<string, int> kept = next.Words().CountBy(word => word).ToDictionary();
        return text.Words().CountBy(word => word).Where(word => word.Value > kept.GetValueOrDefault(word.Key)).Select(word => word.Key).ToHashSet();
    }

    /// <summary>Whether <paramref name="next" /> still has every word of <paramref name="text" /> in the same order, perhaps with others between them.</summary>
    public static bool StandsIn(this string text, string next)
    {
        string[] words = text.Words();
        int found = 0;
        foreach (string word in next.Words())
        {
            if (found < words.Length && words[found] == word)
                found++;
        }

        return found == words.Length;
    }

    /// <summary>Each two neighbours among <paramref name="words" />, joined by a space.</summary>
    public static IEnumerable<string> Pairs(this IReadOnlyList<string> words) => words.Zip(words.Skip(1), (first, second) => $"{first} {second}");
}
