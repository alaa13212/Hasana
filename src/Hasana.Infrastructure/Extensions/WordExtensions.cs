namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the words of a text.</summary>
internal static class WordExtensions
{
    /// <summary>How many times <paramref name="text" /> has each of its words, the parts between its spaces.</summary>
    public static Dictionary<string, int> CountWords(this string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).CountBy(word => word).ToDictionary();
}
