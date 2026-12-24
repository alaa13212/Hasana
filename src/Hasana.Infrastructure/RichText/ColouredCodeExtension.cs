using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace Hasana.Infrastructure.RichText;

/// <summary>Teaches the HTML renderer to write a code block with its colours.</summary>
internal sealed class ColouredCodeExtension : IMarkdownExtension
{
    /// <summary>Has <paramref name="block" /> written with <paramref name="html" /> as its content.</summary>
    public static void Colour(CodeBlock block, string html) => block.SetData(typeof(ColouredCodeExtension), html);

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html)
            html.ObjectRenderers.Replace<CodeBlockRenderer>(new ColouredCodeRenderer());
    }

    private sealed class ColouredCodeRenderer : CodeBlockRenderer
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock obj)
        {
            if (obj.GetData(typeof(ColouredCodeExtension)) is not string coloured)
            {
                base.Write(renderer, obj);
                return;
            }

            renderer.EnsureLine();
            renderer.Write("<pre><code").WriteAttributes(obj).Write('>').Write(coloured).WriteLine("</code></pre>");
        }
    }
}
