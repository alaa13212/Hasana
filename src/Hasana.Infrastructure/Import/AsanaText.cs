using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the plain text Asana keeps into the Markdown Hasana stores, which shows it as it was written.</summary>
internal static partial class AsanaText
{
    /// <summary><paramref name="text" /> with its special characters escaped, its line breaks kept and its lists as lists; empty for no text.</summary>
    public static string ToMarkdown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string[] paragraphs = Paragraphs().Split(text.Replace("\r\n", "\n").Trim());
        return string.Join("\n\n", paragraphs.Select(paragraph => WithBreaks(paragraph.Split('\n'))));
    }

    [GeneratedRegex("\n{2,}")]
    private static partial Regex Paragraphs();

    /// <summary>The start of a list item, its number when it has one.</summary>
    [GeneratedRegex(@"^\s*(?:[-+]|(?<number>\d{1,9})[.)])\s+\S")]
    private static partial Regex ListItem();

    /// <summary>The <paramref name="lines" /> of a paragraph, each on its own: a list item by its mark, any other by a hard break before it.</summary>
    private static string WithBreaks(string[] lines)
    {
        StringBuilder markdown = new(lines[0].EscapeMarkdown());
        bool isInList = ListItem().IsMatch(lines[0]);
        foreach (string line in lines.Skip(1))
        {
            bool isItem = IsItem(line, isInList);
            markdown.Append(isItem ? "\n" : "\\\n").Append(line.EscapeMarkdown());
            isInList |= isItem;
        }

        return markdown.ToString();
    }

    /// <summary>Whether Markdown reads <paramref name="line" /> as a list item; right under a line outside a list, a numbered one only when it is the first.</summary>
    private static bool IsItem(string line, bool isInList) =>
        ListItem().Match(line) is { Success: true } item && (isInList || !item.Groups["number"].Success || int.Parse(item.Groups["number"].Value, CultureInfo.InvariantCulture) == 1);
}
