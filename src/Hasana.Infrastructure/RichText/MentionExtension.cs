using Hasana.Domain.Attachments;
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
    ///     Writes a mention as a link when the item has a page, otherwise as a span, always with its name escaped. A file that is not ready is a span of
    ///     the class <c>mention-blocked</c> with where it stands in <c>data-scan</c>. A private item is an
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

            if (obj.Item.Scan != ScanState.Ready)
            {
                WriteBlocked(renderer, obj.Item);
                return;
            }

            if (obj.Item is { File: { } display, Address: { } location })
            {
                WriteFile(renderer, (location, display, obj.Item.Text));
                return;
            }

            if (obj.Item.Address is { } address)
                renderer.Write("<a href=\"").WriteEscapeUrl(address).Write("\" class=\"mention\">");
            else
                renderer.Write("<span class=\"mention\">");

            renderer.WriteEscape(obj.Item.Text);
            renderer.Write(obj.Item.Address is null ? "</span>" : "</a>");
        }

        /// <summary>The name of a file that is not ready, with no address, for the page to add in words where it stands.</summary>
        private static void WriteBlocked(HtmlRenderer renderer, LinkedItem file)
        {
            renderer.Write(file.File == AttachmentDisplay.Image ? "<span class=\"mention mention-blocked mention-blocked-image\"" : "<span class=\"mention mention-blocked\"");
            renderer.Write(" data-scan=\"").Write(file.Scan.ToString()).Write("\">");
            renderer.WriteEscape(file.Text);
            renderer.Write("</span>");
        }

        /// <summary>A link that opens the file beside the page, holding the picture itself when it is shown in place.</summary>
        private static void WriteFile(HtmlRenderer renderer, (string Address, AttachmentDisplay Display, string Name) file)
        {
            renderer.Write("<a href=\"").WriteEscapeUrl(file.Address).Write("\" class=\"mention\" target=\"_blank\" rel=\"noopener\">");
            if (file.Display == AttachmentDisplay.Image)
            {
                renderer.Write("<img src=\"").WriteEscapeUrl(file.Address).Write("\" loading=\"lazy\" alt=\"");
                renderer.WriteEscape(file.Name);
                renderer.Write("\">");
            }
            else
                renderer.WriteEscape(file.Name);

            renderer.Write("</a>");
        }
    }
}
