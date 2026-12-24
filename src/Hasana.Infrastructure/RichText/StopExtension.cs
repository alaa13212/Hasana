using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;

namespace Hasana.Infrastructure.RichText;

/// <summary>Ends the parsing of a document once its <see cref="CancellationToken" /> is cancelled.</summary>
internal sealed class StopExtension : IMarkdownExtension
{
    /// <summary>The context of a parse that ends with <paramref name="cancellationToken" />.</summary>
    public static MarkdownParserContext ContextOf(CancellationToken cancellationToken)
    {
        MarkdownParserContext context = new();
        context.Properties[typeof(StopExtension)] = cancellationToken;
        return context;
    }

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        pipeline.BlockParsers.Insert(0, new LineStop());
        pipeline.InlineParsers.Insert(0, new InlineStop());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    private static void Check(MarkdownParserContext? context)
    {
        if (context?.Properties.TryGetValue(typeof(StopExtension), out object? kept) == true && kept is CancellationToken cancellationToken)
            cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Checks at each mark that may open something within a line, and opens nothing.</summary>
    private sealed class InlineStop : InlineParser
    {
        private const string MARKS = "[]*_`<!&|~\\\n";

        public InlineStop() => OpeningCharacters = MARKS.ToCharArray();

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            Check(processor.Context);
            return false;
        }
    }

    /// <summary>Checks at each line, and opens nothing.</summary>
    private sealed class LineStop : BlockParser
    {
        public override BlockState TryOpen(BlockProcessor processor)
        {
            Check(processor.Context);
            return BlockState.None;
        }
    }
}
