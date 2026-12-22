using Hasana.Domain.Extensions;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;

namespace Hasana.Infrastructure.RichText;

/// <summary>Teaches the HTML renderer to write an <see cref="IsolatedInline" />.</summary>
internal sealed class IsolationExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html)
            html.ObjectRenderers.Insert(0, new IsolationRenderer());
    }

    private sealed class IsolationRenderer : HtmlObjectRenderer<IsolatedInline>
    {
        protected override void Write(HtmlRenderer renderer, IsolatedInline obj)
        {
            renderer.Write("<bdi dir=\"").Write(obj.Direction.ToHtmlDirection()).Write("\">");
            renderer.WriteChildren(obj);
            renderer.Write("</bdi>");
        }
    }
}
