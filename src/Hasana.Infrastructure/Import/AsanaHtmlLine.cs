using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.Import;

/// <summary>A line of the rich text Asana keeps: its words, and whether all of them are bold, never so in a list item.</summary>
internal readonly partial record struct AsanaHtmlLine(string Text, bool IsBold)
{
    private const string BOLD = "strong";

    private const string LIST_ITEM = "li";

    /// <summary>The tags that end no line.</summary>
    private static readonly HashSet<string> INLINE = [BOLD, "em", "u", "s", "code", "a"];

    /// <summary>The lines of <paramref name="html" /> that hold words, in order; none for no text.</summary>
    public static IReadOnlyList<AsanaHtmlLine> ListOf(string? html)
    {
        List<AsanaHtmlLine> lines = new();
        StringBuilder text = new();
        int boldTags = 0;
        bool isBold = true;
        foreach (Match token in Tokens().Matches(html ?? string.Empty))
        {
            string tag = token.Groups["tag"].Value.ToLowerInvariant();
            bool isEnd = token.Groups["end"].Success;
            if (tag == BOLD)
                boldTags += isEnd ? -1 : 1;
            else if (tag.Length == 0)
                Read(WebUtility.HtmlDecode(token.Value).Split('\n'));
            else if (!INLINE.Contains(tag))
                End();

            isBold &= isEnd || tag != LIST_ITEM;
        }

        End();
        return lines;

        void Read(string[] parts)
        {
            for (int index = 0; index < parts.Length; index++)
            {
                if (index > 0)
                    End();

                text.Append(parts[index]);
                isBold &= boldTags > 0 || string.IsNullOrWhiteSpace(parts[index]);
            }
        }

        void End()
        {
            string line = text.ToString().Trim();
            if (line.Length > 0)
                lines.Add(new AsanaHtmlLine(line, isBold));

            text.Clear();
            isBold = true;
        }
    }

    [GeneratedRegex("<(?<end>/)?(?<tag>[a-zA-Z][a-zA-Z0-9]*)[^>]*>|[^<]+")]
    private static partial Regex Tokens();
}
