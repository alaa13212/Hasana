using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hasana.Domain.Agents;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for plain text.</summary>
internal static class TextExtensions
{
    /// <summary>The most characters of a text from outside that a log message holds.</summary>
    private const int MAX_LOGGED_LENGTH = 500;

    /// <summary><paramref name="text" />, or null when it is empty or only spaces.</summary>
    public static string? NullIfBlank(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>Whether <paramref name="text" /> has a character that shows by itself: neither white space, nor a control, formatting or combining one.</summary>
    public static bool HasVisibleCharacter(this string text) => text.EnumerateRunes().Any(rune => !Rune.IsWhiteSpace(rune)
        && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark));

    /// <summary><paramref name="text" />, cut to its first <paramref name="maxLength" /> characters, one fewer where that would halve a surrogate pair, and trimmed when longer, and whether it was cut.</summary>
    public static (string Text, bool IsCut) Cut(this string text, int maxLength)
    {
        if (text.Length <= maxLength)
            return (text, false);

        int length = maxLength > 0 && char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return (text[..length].Trim(), true);
    }

    /// <summary><paramref name="text" /> as <see cref="Cut" /> leaves it.</summary>
    public static string CutTo(this string text, int maxLength) => text.Cut(maxLength).Text;

    /// <summary><paramref name="text" /> without control characters, and without formatting ones when <paramref name="isFormattingDropped" />, trimmed; empty for no text.</summary>
    public static string AsPlainName(this string? text, bool isFormattingDropped = false) =>
        new string((text ?? string.Empty).Where(character => !char.IsControl(character) && !(isFormattingDropped && char.GetUnicodeCategory(character) == UnicodeCategory.Format)).ToArray()).Trim();

    /// <summary><paramref name="text" /> as a plain name, cut to <paramref name="maxLength" />.</summary>
    public static string AsPlainName(this string? text, int maxLength, bool isFormattingDropped = false) => text.AsPlainName(isFormattingDropped).CutTo(maxLength);

    /// <summary>A client's name for itself, without control and formatting characters, cut to the longest a client's name may be.</summary>
    public static string AsClientName(this string text) => text.AsPlainName(AgentClient.MAX_NAME_LENGTH, isFormattingDropped: true);

    /// <summary><paramref name="text" /> from outside for a log message, without control and formatting characters, cut to <see cref="MAX_LOGGED_LENGTH" />; empty for no text.</summary>
    public static string AsLogText(this string? text) => text.AsPlainName(MAX_LOGGED_LENGTH, isFormattingDropped: true);

    /// <summary>Whether <paramref name="other" /> names the same resource address, a trailing slash and the case of scheme and host aside.</summary>
    public static bool IsSameResource(this string resource, string other) =>
        Uri.TryCreate(resource.TrimEnd('/'), UriKind.Absolute, out Uri? expected) && Uri.TryCreate(other.TrimEnd('/'), UriKind.Absolute, out Uri? actual)
        && Uri.Compare(expected, actual, UriComponents.AbsoluteUri, UriFormat.UriEscaped, StringComparison.Ordinal) == 0;

    /// <summary><paramref name="text" /> with <paramref name="replacement" /> wherever <paramref name="words" /> stand in any case, letters and digits not running on from either end.</summary>
    public static string ReplaceWords(this string text, string words, string replacement) =>
        Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(words) + @"(?![\p{L}\p{N}])", _ => replacement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The lines of <paramref name="text" />, whatever ends each; the end of the last starts no further line.</summary>
    public static IReadOnlyList<string> ToLines(this string text)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        return lines.Length > 1 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /// <summary>The length of the longest part of <paramref name="text" /> between two empty lines.</summary>
    public static int LongestPart(this string text)
    {
        int longest = 0;
        int part = 0;
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            part = line.IsWhiteSpace() ? 0 : part + line.Length + 1;
            longest = Math.Max(longest, part);
        }

        return longest;
    }
}
