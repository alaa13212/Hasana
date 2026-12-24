using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;

namespace Hasana.Application.RichText;

/// <summary>Holds the pipe tables of a pipeline to the limit of <see cref="LimitedTableParser" />.</summary>
internal sealed class TableLimitExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        LineBreakInlineParser lineBreaks = pipeline.InlineParsers.FindExact<LineBreakInlineParser>()!;
        if (!pipeline.InlineParsers.Replace<PipeTableParser>(new LimitedTableParser(lineBreaks)))
            throw new InvalidOperationException("The pipeline reads no pipe tables to limit");
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }
}
