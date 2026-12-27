using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the Markdown an import makes of Asana's texts.</summary>
internal static partial class AsanaMarkdownExtensions
{
    /// <summary>The Mention of <paramref name="link" />, as it is stored.</summary>
    public static string ToMarkdown(this MentionLink link) => $"[]({link.ToAddress()})";

    /// <summary><paramref name="markdown" /> with each exclamation mark right before a Mention kept a character of the text.</summary>
    public static string KeepExclamationMarks(this string markdown) => PictureMark().Replace(markdown, @"\!");

    /// <summary><paramref name="markdown" /> as <see cref="TextExtensions.Cut" /> leaves it, without the Mention or Asana address that would be cut in two, and whether it was cut.</summary>
    public static (string Text, bool IsCut) CutMarkdown(this string markdown, int maxLength)
    {
        if (markdown.Length <= maxLength)
            return (markdown, false);

        Match? halved = Whole().Matches(markdown).TakeWhile(whole => whole.Index < maxLength).LastOrDefault(whole => whole.Index + whole.Length > maxLength);
        return markdown.Cut(halved?.Index ?? maxLength);
    }

    /// <summary><paramref name="markdown" /> as <see cref="CutMarkdown" /> leaves it.</summary>
    public static string CutMarkdownTo(this string markdown, int maxLength) => markdown.CutMarkdown(maxLength).Text;

    /// <summary>An exclamation mark, not escaped, that makes a picture of the Mention after it.</summary>
    [GeneratedRegex(@"(?<=(?<!\\)(?:\\\\)*)!(?=\[\]\(hasana:(?!attachment/))")]
    private static partial Regex PictureMark();

    /// <summary>A Mention or an address of Asana.</summary>
    [GeneratedRegex(@"\[\]\(hasana:[^)]*\)|https?://app\.asana\.com/[^\s\[]*")]
    private static partial Regex Whole();
}
