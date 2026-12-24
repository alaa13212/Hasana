using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Hasana.Application.RichText;

/// <summary>Holds each parse to its <see cref="ParseWork" /> and to the depth of <see cref="NestingLimit" />.</summary>
internal sealed class WorkLimitExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.BlockParsers.Replace<ListBlockParser>(new CountedListParser()))
            throw new InvalidOperationException("The pipeline reads no lists to limit");

        pipeline.BlockParsers.Insert(0, new LineCount());
        pipeline.InlineParsers.Insert(0, new MarkCount());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <summary>Reads lists and counts each line that goes on in one, blank lines too.</summary>
    private sealed class CountedListParser : ListBlockParser
    {
        public override BlockState TryContinue(BlockProcessor processor, Block block)
        {
            ParseWork.In(processor.Context)?.SpendOnList();
            return base.TryContinue(processor, block);
        }
    }

    /// <summary>Counts each line, and opens nothing.</summary>
    private sealed class LineCount : BlockParser
    {
        public override BlockState TryOpen(BlockProcessor processor)
        {
            if (ParseWork.In(processor.Context) is not { } work)
                return BlockState.None;

            work.SpendOnLine(processor.CurrentBlock as ParagraphBlock, processor.CurrentChar);
            if (NestingLimit.IsOver(processor.CurrentContainer))
                throw new TextTooTangledException();

            return BlockState.None;
        }
    }

    /// <summary>Counts each mark that may open something within a line, and opens nothing.</summary>
    private sealed class MarkCount : InlineParser
    {
        private const string MARKS = "[]*_`<!&|~\\\n";

        public MarkCount() => OpeningCharacters = MARKS.ToCharArray();

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            ParseWork.In(processor.Context)?.SpendOnMark(processor.Inline, slice);
            return false;
        }
    }
}
