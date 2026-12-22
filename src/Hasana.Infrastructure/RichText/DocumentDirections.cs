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
            if (block.Inline is not { } line)
                continue;

            AddressIsolation.Isolate(line);
            MarkAddresses(line);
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

    private static void Mark(MarkdownObject part, TextDirection direction) => part.GetAttributes().AddProperty(DIRECTION_ATTRIBUTE, direction.ToHtmlDirection());

    /// <summary>Isolates the text of a list item, without its check box and the space after it, in <paramref name="direction" />.</summary>
    private static void IsolateItem(ContainerInline line, TextDirection direction)
    {
        IsolatedInline isolated = new(direction);
        List<Inline> parts = line.ToList();
        foreach (Inline part in parts)
            part.Remove();

        foreach (Inline part in parts)
            (part is TaskList ? line : isolated).AppendChild(part);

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
            if (AddressIsolation.TextOf(part) is { } words)
                text.Append(words);
            else if (part is ContainerInline inner and not IsolatedInline)
                AppendWords(inner, text);
            else
                text.Append(' ');
        }
    }

    /// <summary>Marks the code and the linked addresses of <paramref name="line" /> left to right.</summary>
    private static void MarkAddresses(ContainerInline line)
    {
        foreach (Inline part in line)
        {
            if (part is ContainerInline inner)
                MarkAddresses(inner);
            else if (part is CodeInline or AutolinkInline)
                Mark(part, TextDirection.Ltr);
        }
    }

    /// <summary>Where a block stands: the direction of the block before it and, for a block of a list, that of the list.</summary>
    private readonly record struct Place(TextDirection Previous, TextDirection? List = null);
}
