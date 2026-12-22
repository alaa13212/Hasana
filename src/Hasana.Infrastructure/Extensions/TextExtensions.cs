using System.Globalization;
using Hasana.Domain.Agents;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for plain text.</summary>
internal static class TextExtensions
{
    /// <summary><paramref name="text" />, or null when it is empty or only spaces.</summary>
    public static string? NullIfBlank(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary><paramref name="text" />, cut to its first <paramref name="maxLength" /> characters and trimmed when longer.</summary>
    public static string CutTo(this string text, int maxLength) => text.Length > maxLength ? text[..maxLength].Trim() : text;

    /// <summary><paramref name="text" /> without control characters, and without formatting ones when <paramref name="isFormattingDropped" />, trimmed and cut to <paramref name="maxLength" />; empty for no text.</summary>
    public static string AsPlainName(this string? text, int maxLength, bool isFormattingDropped = false) =>
        new string((text ?? string.Empty).Where(character => !char.IsControl(character) && !(isFormattingDropped && char.GetUnicodeCategory(character) == UnicodeCategory.Format)).ToArray()).Trim().CutTo(maxLength);

    /// <summary>A client's name for itself, without control and formatting characters, cut to the longest a client's name may be.</summary>
    public static string AsClientName(this string text) => text.AsPlainName(AgentClient.MAX_NAME_LENGTH, isFormattingDropped: true);

    /// <summary>Whether <paramref name="other" /> names the same resource address, a trailing slash and the case of scheme and host aside.</summary>
    public static bool IsSameResource(this string resource, string other) =>
        Uri.TryCreate(resource.TrimEnd('/'), UriKind.Absolute, out Uri? expected) && Uri.TryCreate(other.TrimEnd('/'), UriKind.Absolute, out Uri? actual)
        && Uri.Compare(expected, actual, UriComponents.AbsoluteUri, UriFormat.UriEscaped, StringComparison.Ordinal) == 0;
}
