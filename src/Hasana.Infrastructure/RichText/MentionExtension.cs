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

    /// <summary>Writes a mention as a link when the item has a page, otherwise as a span, always with its name escaped; a private item gets the extra class <c>mention-private</c>.</summary>
    private sealed class MentionRenderer : HtmlObjectRenderer<MentionInline>
    {
        protected override void Write(HtmlRenderer renderer, MentionInline obj)
        {
            string cssClass = obj.Item.IsPrivate ? "mention mention-private" : "mention";
            if (obj.Item.Address is { } address)
                renderer.Write("<a href=\"").WriteEscapeUrl(address).Write("\" class=\"").Write(cssClass).Write("\">");
            else
                renderer.Write("<span class=\"").Write(cssClass).Write("\">");

            renderer.WriteEscape(obj.Item.Text);
            renderer.Write(obj.Item.Address is null ? "</span>" : "</a>");
        }
    }
}
