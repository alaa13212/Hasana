using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Writes the rich text Asana keeps as Markdown: bold, italics, strikethrough, headings, lists, quotes, lines, code and links; other formatting is dropped and its words stay. An address of
///     an Asana item stays one.
/// </summary>
internal sealed partial class AsanaFormatting
{
    private const string PARAGRAPH_BREAK = "\n\n";

    private const string LINE_BREAK = "\\\n";

    private const string RULE = "***";

    private const string ASANA_FILE = "https://app.asana.com/app/asana/-/get_asset?asset_id=";

    private const string PICTURE = "img";

    private const string ORDERED_LIST = "ol";

    private const int MAX_FIRST_NUMBER = 99_999_999;

    private readonly IReadOnlyDictionary<string, long> _people;

    private readonly List<FormattedBlock> _blocks = new();

    private readonly List<FormattedLine> _lines = [new()];

    private AsanaFormatting(IReadOnlyDictionary<string, long> people) => _people = people;

    /// <summary>
    ///     <paramref name="html" /> as Markdown, with each person mentioned as a Mention of who they are among <paramref name="people" />, by Asana id, or as an @ and their name when they are none
    ///     of these; empty for a text without words.
    /// </summary>
    public static string ToMarkdown(string? html, IReadOnlyDictionary<string, long> people) => string.Join(PARAGRAPH_BREAK, BlocksOf(AsanaHtmlNode.ListOf(html), people).Select(block => block.Markdown));

    private static List<FormattedBlock> BlocksOf(IEnumerable<AsanaHtmlNode> nodes, IReadOnlyDictionary<string, long> people)
    {
        AsanaFormatting text = new(people);
        text.ReadAll(nodes, Emphasis.None);
        text.EndParagraphs();
        return text._blocks;
    }

    private void ReadAll(IEnumerable<AsanaHtmlNode> nodes, Emphasis emphasis)
    {
        foreach (AsanaHtmlNode node in nodes)
            Read(node, emphasis);
    }

    private void Read(AsanaHtmlNode node, Emphasis emphasis)
    {
        switch (node.Tag)
        {
            case "":
                AddLines(node.Words, line => _lines[^1].AddWords(line, emphasis));
                break;
            case "strong" or "b":
                ReadAll(node.Children, emphasis | Emphasis.Bold);
                break;
            case "em" or "i":
                ReadAll(node.Children, emphasis | Emphasis.Italic);
                break;
            case "s":
                ReadAll(node.Children, emphasis | Emphasis.Strikethrough);
                break;
            case "code":
                AddLines(node.Words, line => _lines[^1].AddCode(line, emphasis));
                break;
            case "a":
                ReadLink(node, emphasis);
                break;
            case PICTURE:
                if ((node.Gid is { } gid ? ASANA_FILE + gid : node.Attributes.GetValueOrDefault("src")) is { } picture && OpenedAddress().IsMatch(picture))
                    AddAddress(picture, emphasis);
                break;
            case "br":
                _lines.Add(new FormattedLine());
                break;
            case "td" or "th":
                ReadAll(node.Children, emphasis);
                _lines[^1].AddWords(" ", Emphasis.None);
                break;
            case "p" or "div" or "tr" or "li":
                EndParagraphs();
                ReadAll(node.Children, emphasis);
                EndParagraphs();
                break;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                EndParagraphs();
                AddHeading(node);
                break;
            case "ul" or ORDERED_LIST:
                EndParagraphs();
                AddList(node);
                break;
            case "blockquote":
                EndParagraphs();
                AddBlock(string.Join(PARAGRAPH_BREAK, BlocksOf(node.Children, _people).Select(block => block.Markdown)), quoted => string.Join('\n', quoted.Split('\n').Select(line => line.Length == 0 ? ">" : $"> {line}")));
                break;
            case "pre":
                EndParagraphs();
                AddBlock(node.Words.Trim('\n'), code => code.ToCodeBlock());
                break;
            case "hr":
                EndParagraphs();
                _blocks.Add(new FormattedBlock(RULE));
                break;
            default:
                ReadAll(node.Children, emphasis);
                break;
        }
    }

    private void AddLines(string words, Action<string> add)
    {
        string[] lines = words.Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            if (index > 0)
                _lines.Add(new FormattedLine());

            add(lines[index]);
        }
    }

    /// <summary>Makes the lines read so far paragraphs, a blank one between them and a hard break between the lines of each.</summary>
    private void EndParagraphs()
    {
        List<string> paragraph = new();
        foreach (FormattedLine line in _lines.Append(new FormattedLine()))
        {
            if (!line.IsBlank)
            {
                paragraph.Add(line.ToMarkdown());
                continue;
            }

            if (paragraph.Count > 0)
                _blocks.Add(new FormattedBlock(string.Join(LINE_BREAK, paragraph)));

            paragraph.Clear();
        }

        _lines.Clear();
        _lines.Add(new FormattedLine());
    }

    private void AddHeading(AsanaHtmlNode node) =>
        AddBlock(OnOneLine(node), heading => $"{new string('#', node.Tag[1] - '0')} {heading}");

    /// <summary>Adds what <paramref name="write" /> makes of <paramref name="content" />, unless that is empty.</summary>
    private void AddBlock(string content, Func<string, string> write)
    {
        if (!string.IsNullOrWhiteSpace(content))
            _blocks.Add(new FormattedBlock(write(content)));
    }

    /// <summary>What <paramref name="node" /> holds as one line of Markdown.</summary>
    private string OnOneLine(AsanaHtmlNode node)
    {
        AsanaFormatting text = new(_people);
        text.ReadAll(node.Children, Emphasis.None);
        text.EndParagraphs();
        return string.Join(' ', text._blocks.Select(block => block.Markdown.Replace(LINE_BREAK, " ").Replace('\n', ' ')));
    }

    private void AddList(AsanaHtmlNode list)
    {
        List<List<AsanaHtmlNode>> items = new();
        foreach (AsanaHtmlNode child in list.Children)
        {
            if (child.Tag == "li")
                items.Add([.. child.Children]);
            else if (child.Tag is "ul" or ORDERED_LIST && items.Count > 0)
                items[^1].Add(child);
            else if (child.Tag.Length > 0 || !string.IsNullOrWhiteSpace(child.Words))
                items.Add([child]);
        }

        if (items.Count == 0)
            return;

        bool isOrdered = list.Tag == ORDERED_LIST;
        char usual = isOrdered ? '.' : '-';
        char mark = _blocks.Count > 0 && _blocks[^1].ListMark == usual ? isOrdered ? ')' : '+' : usual;
        int number = int.TryParse(list.Attributes.GetValueOrDefault("start"), NumberStyles.None, CultureInfo.InvariantCulture, out int first) && first <= MAX_FIRST_NUMBER ? first : 1;
        List<string> written = items.Select((item, index) => WriteItem(BlocksOf(item, _people), isOrdered ? $"{number + index}{mark}" : mark.ToString())).ToList();
        _blocks.Add(new FormattedBlock(string.Join('\n', written)) { ListMark = mark, CanStandUnderWords = written[0].Contains(' ') && (!isOrdered || number == 1) });
    }

    private static string WriteItem(List<FormattedBlock> blocks, string mark)
    {
        string indent = new(' ', mark.Length + 1);
        string item = mark;
        for (int index = 0; index < blocks.Count; index++)
        {
            string gap = index == 0 ? " " : (blocks[index].CanStandUnderWords ? "\n" : PARAGRAPH_BREAK) + indent;
            item += gap + blocks[index].IndentedBy(indent);
        }

        return item;
    }

    private void ReadLink(AsanaHtmlNode link, Emphasis emphasis)
    {
        if (link.Mentioned is { } person)
        {
            _lines[^1].AddLink(person.ToMarkdown(_people), emphasis);
            return;
        }

        string words = link.Words.Trim();
        bool isOfAsana = link.Address is { } linked && AsanaAddress().IsMatch(linked);
        bool hasAddress = words.Contains(AsanaLinks.LINK_MARK, StringComparison.Ordinal);
        bool isBare = words.Length == 0 || words == link.Address || link.IsNamedByAsana || (isOfAsana && hasAddress && !words.Any(char.IsWhiteSpace));
        bool hasPicture = link.WithDescendants().Any(node => node.Tag == PICTURE);
        if (link.Address is not { } address || !OpenedAddress().IsMatch(address))
        {
            ReadAll(link.Children, emphasis);
            return;
        }

        if (hasPicture || (!isBare && hasAddress))
        {
            ReadAll(link.Children, emphasis);
            if (!words.Contains(address, StringComparison.Ordinal) && !(hasPicture && isOfAsana))
            {
                _lines[^1].AddWords(" ", emphasis);
                AddAddress(address, emphasis);
            }

            return;
        }

        if (link.IsNamedByAsana)
        {
            _lines[^1].AddLink(ToLink(address), emphasis);
            return;
        }

        if (isBare)
        {
            AddAddress(address, emphasis);
            return;
        }

        AddSpaceWhen(char.IsWhiteSpace(link.Words[0]));
        _lines[^1].AddLink($"[{OnOneLine(link)}]({Escape(address)})", emphasis);
        AddSpaceWhen(char.IsWhiteSpace(link.Words[^1]));

        void AddSpaceWhen(bool isApart)
        {
            if (isApart)
                _lines[^1].AddWords(" ", emphasis);
        }
    }

    /// <summary>Adds <paramref name="address" /> without other words: one of Asana as words, any other as a link.</summary>
    private void AddAddress(string address, Emphasis emphasis) => _lines[^1].AddLink(AsanaAddress().IsMatch(address) ? Escape(address) : ToLink(address), emphasis);

    /// <summary><paramref name="address" /> as a link that shows it.</summary>
    private static string ToLink(string address) => $"<{WithoutBreakingMarks(address)}>";

    /// <summary><paramref name="address" /> as it may stand in a link of Markdown.</summary>
    private static string Escape(string address) => WithoutBreakingMarks(address).EscapeMarkdown();

    private static string WithoutBreakingMarks(string address) => BreakingMark().Replace(address, mark => Uri.HexEscape(mark.Value[0]));

    [GeneratedRegex(@"^https?://app\.asana\.com/")]
    private static partial Regex AsanaAddress();

    /// <summary>An address that Hasana opens for a reader.</summary>
    [GeneratedRegex("^(?:https?://|mailto:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpenedAddress();

    /// <summary>A character that would end a link in Markdown.</summary>
    [GeneratedRegex(@"[\x00-\x20()<>\[\]\\]")]
    private static partial Regex BreakingMark();
}
