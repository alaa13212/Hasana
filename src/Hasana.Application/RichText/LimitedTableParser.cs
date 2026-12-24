using Markdig.Extensions.Tables;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Application.RichText;

/// <summary>
///     Reads pipe tables while the empty cells that fill up the short rows of a document's tables stay at most <see cref="MAX_FILLED_CELLS" />;
///     a table that would take them over it stays text.
/// </summary>
internal sealed class LimitedTableParser(LineBreakInlineParser lineBreaks) : PipeTableParser(lineBreaks), IPostInlineProcessor
{
    /// <summary>How many empty cells the short rows of all tables of a document together may be filled up with.</summary>
    private const int MAX_FILLED_CELLS = 5_000;

    /// <summary>How many pipes a row may leave out at its two ends without lacking a cell.</summary>
    private const int OUTER_PIPES = 2;

    bool IPostInlineProcessor.PostProcess(InlineProcessor state, Inline? root, Inline? lastChild, int postInlineProcessorIndex, bool isFinalProcessing)
    {
        if (!isFinalProcessing || root is not ContainerInline container || state.ParserStates[Index] is null)
            return PostProcess(state, root, lastChild, postInlineProcessorIndex, isFinalProcessing);

        MarkdownDocument document = state.Document;
        long filled = (document.GetData(typeof(LimitedTableParser)) as long? ?? 0) + FilledCellsOf(container);
        if (filled > MAX_FILLED_CELLS)
        {
            KeepAsText(container);
            state.ParserStates[Index] = null!;
            return true;
        }

        bool isTable = !PostProcess(state, root, lastChild, postInlineProcessorIndex, isFinalProcessing);
        if (isTable)
            document.SetData(typeof(LimitedTableParser), filled);

        return !isTable;
    }

    /// <summary>How many cells the rows between the pipes of <paramref name="container" /> lack to be as wide as the widest, leaving out up to <see cref="OUTER_PIPES" /> for each row.</summary>
    private static long FilledCellsOf(ContainerInline container)
    {
        long rows = 1;
        long pipes = 0;
        long widest = 0;
        long width = 0;
        foreach (Inline inline in container.FindDescendants<Inline>())
        {
            if (inline is PipeTableDelimiterInline)
            {
                pipes++;
                width++;
                widest = Math.Max(widest, width);
            }
            else if (inline is LineBreakInline { IsBackslash: false } && pipes > 0)
            {
                rows++;
                width = 0;
            }
        }

        return Math.Max(0, rows * (widest - OUTER_PIPES) - pipes);
    }

    private static void KeepAsText(ContainerInline container)
    {
        foreach (PipeTableDelimiterInline pipe in container.FindDescendants<PipeTableDelimiterInline>().ToList())
            pipe.ReplaceByLiteral();
    }
}
