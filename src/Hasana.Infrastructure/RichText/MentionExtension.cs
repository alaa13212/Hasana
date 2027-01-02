using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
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
    ///     Writes a mention as a link when the item has a page, otherwise as a span, with its kind in <c>data-kind</c>, always with its name escaped and isolated in its own direction. A file that is not ready is a span of
    ///     the class <c>mention-blocked</c> with where it stands in <c>data-scan</c>. A private item is an
    ///     empty span of the classes <c>mention mention-private</c> with its kind in <c>data-kind</c>, for the page to fill in with words.
    /// </summary>
    private sealed class MentionRenderer : HtmlObjectRenderer<MentionInline>
    {
        protected override void Write(HtmlRenderer renderer, MentionInline obj)
        {
            string kind = obj.Kind.ToString().ToLowerInvariant();
            if (obj.Item.PrivateKind is not null)
            {
                renderer.Write("<span class=\"mention mention-private\" data-kind=\"").Write(kind).Write("\"></span>");
                return;
            }

            if (obj.Item.Scan != ScanState.Ready)
            {
                WriteBlocked(renderer, obj.Item);
                return;
            }

            if (obj.Item is { File: { } display, Address: { } location })
            {
                WriteFile(renderer, new ShownFile(location, display, obj.Item.Text, obj.Item.Size, obj.Item.ViewedId));
                return;
            }

            if (obj.Item.Address is { } address)
                renderer.Write("<a href=\"").WriteEscapeUrl(address).Write("\" class=\"mention\"");
            else
                renderer.Write("<span class=\"mention\"");

            renderer.Write(" data-kind=\"").Write(kind).Write("\" dir=\"auto\">");

            renderer.WriteEscape(obj.Item.Text);
            renderer.Write(obj.Item.Address is null ? "</span>" : "</a>");
        }

        /// <summary>The name of a file that is not ready and where it stands, with no address.</summary>
        private static void WriteBlocked(HtmlRenderer renderer, LinkedItem file)
        {
            renderer.Write(BlockedFileMarkup.OpeningTagOf(file.Scan, file.File == AttachmentDisplay.Image));
            renderer.WriteEscape(file.Text);
            renderer.Write(BlockedFileMarkup.CLOSING_TAG);
        }

        /// <summary>A link that opens the file in the Attachment viewer or beside the page, holding the picture itself when it is shown in place, and followed by a player for audio.</summary>
        private static void WriteFile(HtmlRenderer renderer, ShownFile file)
        {
            if (file.Display == AttachmentDisplay.Audio)
                renderer.Write("<span class=\"audio-file\">");

            renderer.Write("<a href=\"").WriteEscapeUrl(file.Address).Write("\" class=\"mention\"");
            if (file.Display is not (AttachmentDisplay.Image or AttachmentDisplay.Audio))
                renderer.Write(" data-kind=\"attachment\"");

            renderer.Write(" dir=\"auto\" target=\"_blank\" rel=\"noopener\"");
            if (file.ViewedId is { } viewedId)
                renderer.Write($" {ViewerLinkMarkup.ATTRIBUTE}=\"{viewedId.ToInvariantString()}\"");

            renderer.Write('>');
            if (file.Display == AttachmentDisplay.Image)
            {
                renderer.Write("<img src=\"").WriteEscapeUrl(file.Address).Write("\" loading=\"lazy\" alt=\"");
                renderer.WriteEscape(file.Name);
                renderer.Write("\" data-size=\"").Write(file.Size.ToString().ToLowerInvariant()).Write("\">");
            }
            else
                renderer.WriteEscape(file.Name);

            renderer.Write("</a>");
            if (file.Display == AttachmentDisplay.Audio)
                WritePlayer(renderer, file);
        }

        private static void WritePlayer(HtmlRenderer renderer, ShownFile file)
        {
            renderer.Write("<audio src=\"").WriteEscapeUrl(file.Address).Write("\" controls preload=\"none\" aria-label=\"");
            renderer.WriteEscape(file.Name);
            renderer.Write("\"></audio></span>");
        }
    }

    /// <summary>A file that is ready, with where it is read, how wide it shows when it is a picture, and its id when a click opens it in the Attachment viewer.</summary>
    private readonly record struct ShownFile(string Address, AttachmentDisplay Display, string Name, PictureSize Size, long? ViewedId);
}
