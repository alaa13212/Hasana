using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Agents;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for plain text.</summary>
internal static class TextExtensions
{
    private static readonly Regex MARKDOWN_LINK = new(@"!?\[([^\[\]]*)\]\([^()\s]*\)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>Markdown with each link and picture reduced to its words.</summary>
    public static string WithoutLinkAddresses(this string markdown) => MARKDOWN_LINK.Replace(markdown, "$1");

    /// <summary><paramref name="text" />, cut to its first <paramref name="maxLength" /> characters and trimmed when longer.</summary>
    public static string CutTo(this string text, int maxLength) => text.Length > maxLength ? text[..maxLength].Trim() : text;

    /// <summary>A client's name for itself, without control and formatting characters, cut to the longest a client's name may be.</summary>
    public static string AsClientName(this string text) => new string(text.Where(character => !char.IsControl(character) && char.GetUnicodeCategory(character) != UnicodeCategory.Format).ToArray())
        .Trim().CutTo(AgentClient.MAX_NAME_LENGTH);

    /// <summary>Whether <paramref name="other" /> names the same resource address, a trailing slash and the case of scheme and host aside.</summary>
    public static bool IsSameResource(this string resource, string other) =>
        Uri.TryCreate(resource.TrimEnd('/'), UriKind.Absolute, out Uri? expected) && Uri.TryCreate(other.TrimEnd('/'), UriKind.Absolute, out Uri? actual)
        && Uri.Compare(expected, actual, UriComponents.AbsoluteUri, UriFormat.UriEscaped, StringComparison.Ordinal) == 0;
}
