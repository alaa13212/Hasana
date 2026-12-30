using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the text Asana keeps into the Markdown Hasana stores, which shows it as it was written.</summary>
internal static partial class AsanaText
{
    private const char ESCAPE = '\\';

    /// <summary>
    ///     The rich form of <paramref name="writing" /> with its formatting, and with each person mentioned as a Mention of who they are among <paramref name="people" />, by Asana id, or as an @
    ///     and their name when they are none of these; the plain form, as <see cref="ToMarkdown(string)" /> gives it, when the rich one holds nothing.
    /// </summary>
    public static string ToMarkdown(AsanaWriting writing, IReadOnlyDictionary<string, long> people)
    {
        string formatted = AsanaFormatting.ToMarkdown(writing.Html, people);
        return formatted.Length > 0 ? formatted : ToMarkdown(writing.Plain);
    }

    /// <summary><paramref name="text" /> with its special characters escaped, its line breaks kept, its lists as lists and its checklists as plain ones; empty for no text.</summary>
    public static string ToMarkdown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string[] paragraphs = Paragraphs().Split(text.Replace("\r\n", "\n").Trim());
        return string.Join("\n\n", paragraphs.Select(paragraph => WithBreaks(paragraph.Split('\n')))).ToStoredMarkdown();
    }

    [GeneratedRegex("\n{2,}")]
    private static partial Regex Paragraphs();

    /// <summary>The start of a list item, its number when it has one.</summary>
    [GeneratedRegex(@"^\s*(?:[-+]|(?<number>\d{1,9})[.)])\s+\S")]
    private static partial Regex ListItem();

    /// <summary>The <paramref name="lines" /> of a paragraph, each on its own: a list item by its mark, any other by a hard break before it.</summary>
    private static string WithBreaks(string[] lines)
    {
        StringBuilder markdown = new(ToMarkdownLine(lines[0]));
        bool isInList = ListItem().IsMatch(lines[0]);
        foreach (string line in lines.Skip(1))
        {
            bool isItem = IsItem(line, isInList);
            markdown.Append(isItem ? "\n" : "\\\n").Append(ToMarkdownLine(line));
            isInList |= isItem;
        }

        return markdown.ToString();
    }

    /// <summary>Whether Markdown reads <paramref name="line" /> as a list item; right under a line outside a list, a numbered one only when it is the first.</summary>
    private static bool IsItem(string line, bool isInList) =>
        ListItem().Match(line) is { Success: true } item && (isInList || !item.Groups["number"].Success || int.Parse(item.Groups["number"].Value, CultureInfo.InvariantCulture) == 1);

    /// <summary><paramref name="line" /> with its special characters escaped, and without the box of a checklist item, whose words stay words; an item of only a box keeps it.</summary>
    private static string ToMarkdownLine(string line)
    {
        int start = ListItem().Match(line) is { Success: true } item ? item.Length - 1 : line.Length;
        if (ChecklistMarks.IsOnlyBoxes(line[start..]))
            return line[..start].EscapeMarkdown() + line[start..];

        int boxes = ChecklistMarks.LengthIn(line[start..]);
        string words = line[(start + boxes)..];
        if (boxes == 0 || ChecklistMarks.EscapeIndexIn(words) is not { } index)
            return (line[..start] + words).EscapeMarkdown();

        string rest = words[index..].EscapeMarkdown();
        return $"{(line[..start] + words[..index]).EscapeMarkdown()}{(rest[0] == ESCAPE ? null : ESCAPE)}{rest}";
    }
}
