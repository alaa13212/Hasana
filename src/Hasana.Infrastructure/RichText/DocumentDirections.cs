using System.Text;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>Gives each part of a document the direction it shows in.</summary>
internal static class DocumentDirections
{
    private const string DIRECTION_ATTRIBUTE = "dir";

    /// <summary>
    ///     Writes a direction on every paragraph, heading, list, quote, table and table cell of <paramref name="document" />, from the words in it, and
    ///     isolates its code and web addresses left to right. A block without words follows the block before it, or else the whole document.
    /// </summary>
    public static void Write(MarkdownDocument document)
    {
        foreach (LeafBlock block in document.Descendants<LeafBlock>().ToList())
        {
            if (block.Inline is { } line)
                IsolateAddresses(line);
        }

        WriteBlocks(document, new Place(DirectionOf(document) ?? TextDirection.Ltr));
    }

    /// <summary>Writes the direction of each block in <paramref name="blocks" /> and answers that of the last.</summary>
    private static TextDirection WriteBlocks(ContainerBlock blocks, Place place)
    {
        foreach (Block block in blocks)
            place = place with { Previous = WriteBlock(block, place) };

        return place.Previous;
    }

    private static TextDirection WriteBlock(Block block, Place place)
    {
        switch (block)
        {
            case ListBlock list when place.List is { } outer:
                Mark(list, outer);
                WriteBlocks(list, new Place(outer, outer));
                return outer;
            case ListBlock list:
                TextDirection direction = MarkOwn(list, place);
                WriteBlocks(list, new Place(direction, direction));
                return direction;
            case QuoteBlock or Table:
                TextDirection whole = MarkOwn(block, place);
                WriteBlocks((ContainerBlock)block, new Place(whole));
                return whole;
            case TableCell cell:
                return MarkOwn(cell, place);
            case ContainerBlock inner:
                return WriteBlocks(inner, place);
            case LeafBlock { Inline: { } text } line when place.List is { } side:
                Mark(line, side);
                TextDirection own = DirectionOf(line) ?? place.Previous;
                if (own != side)
                    IsolateItem(text, own);

                return own;
            case LeafBlock { Inline: not null }:
                return MarkOwn(block, place);
            default:
                return place.Previous;
        }
    }

    private static TextDirection MarkOwn(Block block, Place place)
    {
        TextDirection direction = DirectionOf(block) ?? place.Previous;
        Mark(block, direction);
        return direction;
    }

    private static void Mark(MarkdownObject part, TextDirection direction) => part.GetAttributes().AddProperty(DIRECTION_ATTRIBUTE, direction.ToHtml());

    /// <summary>Isolates the text of a list item, without its check box and the space after it, in <paramref name="direction" />.</summary>
    private static void IsolateItem(ContainerInline line, TextDirection direction)
    {
        IsolatedInline isolated = new(direction);
        foreach (Inline part in line.Where(part => part is not TaskList).ToList())
        {
            part.Remove();
            isolated.AppendChild(part);
        }

        if (line.LastChild is TaskList && isolated.FirstChild is LiteralInline start)
        {
            start.Content.TrimStart();
            line.AppendChild(new LiteralInline(" "));
        }

        line.AppendChild(isolated);
    }

    private static TextDirection? DirectionOf(Block block)
    {
        StringBuilder text = new();
        AppendWords(block, text);
        return WordTally.Of(text.ToString()).Direction;
    }

    /// <summary>Adds the text of <paramref name="block" /> that counts for its direction: all but its code, addresses and mentions.</summary>
    private static void AppendWords(Block block, StringBuilder text)
    {
        if (block is ContainerBlock blocks)
        {
            foreach (Block inner in blocks)
                AppendWords(inner, text);
        }
        else if (block is LeafBlock { Inline: { } line })
        {
            AppendWords(line, text);
            text.Append(' ');
        }
    }

    private static void AppendWords(ContainerInline line, StringBuilder text)
    {
        foreach (Inline part in line)
        {
            if (TextOf(part) is { } words)
                text.Append(words);
            else if (part is ContainerInline inner and not IsolatedInline)
                AppendWords(inner, text);
            else
                text.Append(' ');
        }
    }

    private static string? TextOf(Inline part) => part switch
    {
        LiteralInline literal => literal.Content.ToString(),
        HtmlEntityInline entity => entity.Transcoded.ToString(),
        _ => null,
    };

    /// <summary>Marks the code and the linked addresses of <paramref name="line" /> left to right and isolates the web addresses typed into its text.</summary>
    private static void IsolateAddresses(ContainerInline line)
    {
        List<Inline> run = new();
        foreach (Inline part in line.ToList())
        {
            if (TextOf(part) is not null)
            {
                run.Add(part);
                continue;
            }

            IsolateAddresses(run);
            run.Clear();
            if (part is ContainerInline inner)
                IsolateAddresses(inner);
            else if (part is CodeInline or AutolinkInline)
                Mark(part, TextDirection.Ltr);
        }

        IsolateAddresses(run);
    }

    /// <summary>Replaces <paramref name="run" />, neighbouring pieces of plain text, by the same text with its web addresses isolated.</summary>
    private static void IsolateAddresses(List<Inline> run)
    {
        string text = string.Concat(run.Select(TextOf));
        IReadOnlyList<Range> addresses = text.WebAddresses();
        if (addresses.Count == 0)
            return;

        int position = 0;
        foreach (Range address in addresses)
        {
            run[0].InsertBefore(new LiteralInline(text[position..address.Start]));
            IsolatedInline isolated = new(TextDirection.Ltr);
            isolated.AppendChild(new LiteralInline(text[address]));
            run[0].InsertBefore(isolated);
            position = address.End.Value;
        }

        run[0].InsertBefore(new LiteralInline(text[position..]));
        foreach (Inline part in run)
            part.Remove();
    }

    /// <summary>Where a block stands: the direction of the block before it and, for a block of a list, that of the list.</summary>
    private readonly record struct Place(TextDirection Previous, TextDirection? List = null);
}
