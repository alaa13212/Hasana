namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for text a person writes.</summary>
public static class TextExtensions
{
    private static readonly char[] LINK_TEXT_SPECIALS = ['\\', '[', ']'];

    /// <summary><paramref name="text" /> with the characters that would end a Markdown link's text escaped.</summary>
    public static string EscapeMarkdownLinkText(this string text) =>
        text.IndexOfAny(LINK_TEXT_SPECIALS) < 0 ? text : string.Concat(text.Select(character => LINK_TEXT_SPECIALS.Contains(character) ? $"\\{character}" : character.ToString()));

    /// <summary><paramref name="text" /> followed by <paramref name="word" /> and a space, with a space between them unless the text is empty or already ends in one.</summary>
    public static string AppendWord(this string text, string word) =>
        text.Length == 0 || char.IsWhiteSpace(text[^1]) ? $"{text}{word} " : $"{text} {word} ";
}
