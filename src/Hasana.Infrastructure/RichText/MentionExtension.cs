using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;

namespace Hasana.Infrastructure.RichText;

/// <summary>Teaches the HTML renderer to write a <see cref="MentionInline" />.</summary>
internal sealed class MentionExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html)
            html.ObjectRenderers.Add(new MentionRenderer());
    }

    /// <summary>
    ///     Writes a mention as a link when the item has a page, otherwise as a span, always with its name escaped. A private item is an
    ///     empty span of the classes <c>mention mention-private</c> with its kind in <c>data-kind</c>, for the page to fill in with words.
    /// </summary>
    private sealed class MentionRenderer : HtmlObjectRenderer<MentionInline>
    {
        protected override void Write(HtmlRenderer renderer, MentionInline obj)
        {
            if (obj.Item.PrivateKind is { } kind)
            {
                renderer.Write("<span class=\"mention mention-private\" data-kind=\"").Write(kind.ToString().ToLowerInvariant()).Write("\"></span>");
                return;
            }

            if (obj.Item.Address is { } address)
                renderer.Write("<a href=\"").WriteEscapeUrl(address).Write("\" class=\"mention\">");
            else
                renderer.Write("<span class=\"mention\">");

            renderer.WriteEscape(obj.Item.Text);
            renderer.Write(obj.Item.Address is null ? "</span>" : "</a>");
        }
    }
}
