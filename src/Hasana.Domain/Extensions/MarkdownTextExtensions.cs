namespace Hasana.Domain.Extensions;

/// <summary>Helpers for text put into Markdown.</summary>
public static class MarkdownTextExtensions
{
    private static readonly char[] LINK_TEXT_SPECIALS = ['\\', '[', ']', '`', '<', '|'];

    /// <summary><paramref name="text" /> on one line, with the characters that would end or break a Markdown link's text escaped.</summary>
    public static string EscapeMarkdownLinkText(this string text)
    {
        string line = text.ReplaceLineEndings(" ");
        return line.IndexOfAny(LINK_TEXT_SPECIALS) < 0 ? line : string.Concat(line.Select(character => LINK_TEXT_SPECIALS.Contains(character) ? $"\\{character}" : character.ToString()));
    }
}
