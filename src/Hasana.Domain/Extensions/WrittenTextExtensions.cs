namespace Hasana.Domain.Extensions;

/// <summary>Helpers for text a person is writing.</summary>
public static class WrittenTextExtensions
{
    /// <summary>This Markdown with <paramref name="later" /> in paragraphs of its own after it; just one of them when the other is blank.</summary>
    public static string FollowedBy(this string text, string later) =>
        string.IsNullOrWhiteSpace(later) ? text : string.IsNullOrWhiteSpace(text) ? later : $"{text}\n\n{later}";

    /// <summary><paramref name="text" /> followed by <paramref name="word" /> and a space, with a space between them unless the text is empty or already ends in one.</summary>
    public static string AppendWord(this string text, string word) =>
        text.Length == 0 || char.IsWhiteSpace(text[^1]) ? $"{text}{word} " : $"{text} {word} ";
}
