using System.Text.RegularExpressions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The addresses that stand for a task's attachments in imported text, as <see cref="AsanaText" /> stores them, with Markdown's special characters escaped.</summary>
internal static partial class AsanaAttachmentLinks
{
    private const string GID_GROUP = "gid";

    private const string MARK_GROUP = "mark";

    /// <summary>
    ///     <paramref name="markdown" /> with the address of each attachment among <paramref name="arrived" />, by Asana id, written as the attachment it became: a stored picture in place, any other
    ///     attachment, and one that a link leads to, as a link to it.
    /// </summary>
    public static string ToHasana(string markdown, IReadOnlyDictionary<string, Attachment> arrived) => arrived.Count == 0 ? markdown : markdown.ReplaceOutsideCode(Addresses(), address =>
    {
        string digits = address.Groups[GID_GROUP].Value;
        bool isLinked = address.Groups[AsanaLinks.LINK_GROUP].Success;
        if (GidAtStartOf(digits, arrived) is not { } gid || (isLinked && gid != digits))
            return address.Value;

        string link = new MentionLink(MentionKind.Attachment, arrived[gid].Id).ToMarkdown();
        string mark = address.Groups[MARK_GROUP].Value;
        string keptMark = mark.Length > 0 ? $@"\{mark}" : mark;
        if (isLinked)
            return keptMark + AsanaLinks.BesideWordsOf(address, link);

        bool isPicture = arrived[gid] is { Url: null } file && AttachmentMedia.Of(file.Name).IsPicture;
        string shown = isPicture ? $"{mark}!{link}" : keptMark + link;
        return shown + digits[gid.Length..];
    });

    /// <summary>The longest Asana id among <paramref name="arrived" /> that <paramref name="digits" /> start with; null for none.</summary>
    private static string? GidAtStartOf(string digits, IReadOnlyDictionary<string, Attachment> arrived) =>
        arrived.Keys.Where(gid => digits.StartsWith(gid, StringComparison.Ordinal)).MaxBy(gid => gid.Length);

    /// <summary>The address of an attachment with the link it is of, and the exclamation mark right before it.</summary>
    [GeneratedRegex(@"(?:(?<=(?<!\\)(?:\\\\)*)(?<mark>!))?" + AsanaLinks.LINK_START + @"https?://app\.asana\.com/app/asana/-/get\\?_asset\?asset\\?_id=(?<gid>[0-9]+)(?(" + AsanaLinks.LINK_GROUP + @")[^\s()<>]*)" + AsanaLinks.LINK_END,
        RegexOptions.CultureInvariant)]
    private static partial Regex Addresses();
}
