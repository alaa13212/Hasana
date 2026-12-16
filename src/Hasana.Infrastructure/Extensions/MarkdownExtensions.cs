using System.Text;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.RichText;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for Markdown text: its syntax tree, its mentions and its HTML.</summary>
internal static class MarkdownExtensions
{
    private static readonly HashSet<string> ALLOWED_SCHEMES = new(["https", "http", "mailto"], StringComparer.OrdinalIgnoreCase);

    private static readonly MarkdownPipeline PIPELINE = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .UseTaskLists()
        .UsePreciseSourceLocation()
        .Use<MentionExtension>()
        .Build();

    /// <summary>The syntax tree of <paramref name="markdown" /> as CommonMark with tables, strikethrough and task lists, with raw HTML read as text.</summary>
    public static MarkdownDocument ParseMarkdown(this string markdown) => Markdown.Parse(markdown, PIPELINE);

    /// <summary>The person, task, team, project and portfolio links of <paramref name="markdown" />, each once, in the order they first appear.</summary>
    public static IReadOnlyList<MentionLink> Mentions(this string markdown) => markdown.ParseMarkdown().Mentions();

    /// <summary>The person, task, team, project and portfolio links of the document, each once, in the order they first appear.</summary>
    public static IReadOnlyList<MentionLink> Mentions(this MarkdownDocument document)
    {
        List<MentionLink> mentions = new();
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => !link.IsImage))
        {
            if (MentionLink.TryParse(link.Url, out MentionLink mention) && mention.Kind != MentionKind.Attachment && !mentions.Contains(mention))
                mentions.Add(mention);
        }

        return mentions;
    }

    /// <summary>
    ///     The text a reader sees in the document: its words, code and link labels, without a mention or an inline attachment. Removes
    ///     those links from the document.
    /// </summary>
    public static string PlainText(this MarkdownDocument document)
    {
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => MentionLink.TryParse(link.Url, out _)).ToList())
            link.Remove();

        StringBuilder text = new();
        foreach (MarkdownObject node in document.Descendants())
        {
            switch (node)
            {
                case LeafBlock { Inline: null } block:
                    text.Append(' ').Append(block.Lines.ToString()).Append(' ');
                    break;
                case LeafBlock:
                    text.Append(' ');
                    break;
                case LiteralInline literal:
                    text.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    text.Append(code.Content);
                    break;
                case AutolinkInline autolink when !MentionLink.TryParse(autolink.Url, out _):
                    text.Append(autolink.Url);
                    break;
                case HtmlEntityInline entity:
                    text.Append(entity.Transcoded.ToString());
                    break;
                case LineBreakInline:
                    text.Append(' ');
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>The ids of the attachments the document links to or shows, each once.</summary>
    public static long[] AttachmentIds(this MarkdownDocument document) => document.Descendants<LinkInline>()
        .Select(link => MentionLink.TryParse(link.Url, out MentionLink target) && target.Kind == MentionKind.Attachment ? target.Id : 0)
        .Where(id => id > 0)
        .Distinct()
        .ToArray();

    /// <summary>
    ///     The document as HTML. A mention in <paramref name="items" /> shows that item, any other shows an empty private element of its
    ///     kind, never its bracket text. A link with another address that is not https, http or mailto
    ///     shows only its bracket text. An image from another site shows as a link.
    /// </summary>
    public static string ToHtml(this MarkdownDocument document, IReadOnlyDictionary<MentionLink, LinkedItem> items)
    {
        Mentioned mentioned = new(items);
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
            Settle(link, mentioned);

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().Where(autolink => !autolink.IsEmail && !HasAllowedScheme(autolink.Url)).ToList())
            autolink.ReplaceBy(new LiteralInline(autolink.Url));

        return Markdown.ToHtml(document, PIPELINE);
    }

    /// <summary>
    ///     The text of <paramref name="markdown" /> as written, with every Hasana link replaced by the text of its item in
    ///     <paramref name="items" /> or, for a private item, by the <see cref="PrivateMark" /> of its kind. <paramref name="document" /> is the
    ///     syntax tree of <paramref name="markdown" />.
    /// </summary>
    public static string NameMentions(this MarkdownDocument document, string markdown, IReadOnlyDictionary<MentionLink, LinkedItem> items)
    {
        Mentioned mentioned = new(items);
        List<(SourceSpan Span, string Name)> found = new();
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => MentionLink.TryParseKind(link.Url, out _)))
        {
            MentionLink.TryParseKind(link.Url, out MentionKind kind);
            LinkedItem item = mentioned.Show(kind, link);
            found.Add((link.Span, item.PrivateKind is null ? item.Text : PrivateMark.Of(kind).ToString()));
        }

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().Where(autolink => MentionLink.TryParseKind(autolink.Url, out _)))
        {
            MentionLink.TryParseKind(autolink.Url, out MentionKind kind);
            found.Add((autolink.Span, PrivateMark.Of(kind).ToString()));
        }

        foreach (LinkReferenceDefinition definition in document.Descendants<LinkReferenceDefinition>().Where(definition => MentionLink.TryParseKind(definition.Url, out _)))
            found.Add((definition.Span, string.Empty));

        List<(SourceSpan Span, string Name)> outermost = new();
        int lastEnd = -1;
        foreach ((SourceSpan span, string name) in found.OrderBy(item => item.Span.Start))
        {
            if (span.Start <= lastEnd)
                continue;

            outermost.Add((span, name));
            lastEnd = span.End;
        }

        StringBuilder text = new(markdown);
        foreach ((SourceSpan span, string name) in Enumerable.Reverse(outermost))
            text.Remove(span.Start, span.Length).Insert(span.Start, name);

        return text.ToString();
    }

    private static void Settle(LinkInline link, Mentioned mentioned)
    {
        if (MentionLink.TryParseKind(link.Url, out MentionKind kind))
        {
            link.ReplaceBy(new MentionInline(mentioned.Show(kind, link)), false);
            return;
        }

        if (!HasAllowedScheme(link.Url))
            KeepOnlyText(link);
        else
            link.IsImage = false;
    }

    private static bool HasAllowedScheme(string? address)
    {
        int colon = address?.IndexOf(':') ?? -1;
        return colon > 0 && ALLOWED_SCHEMES.Contains(address![..colon]);
    }

    private static void KeepOnlyText(LinkInline link)
    {
        Inline? child = link.FirstChild;
        while (child is not null)
        {
            Inline? next = child.NextSibling;
            child.Remove();
            link.InsertBefore(child);
            child = next;
        }

        link.Remove();
    }

    private sealed record Mentioned(IReadOnlyDictionary<MentionLink, LinkedItem> Items)
    {
        /// <summary>What the link shows: only an attached file is written as an image, and a picture written as a link stays one.</summary>
        public LinkedItem Show(MentionKind kind, LinkInline link)
        {
            if (!MentionLink.TryParse(link.Url, out MentionLink target) || !Items.TryGetValue(target, out LinkedItem item) || (link.IsImage && item.File is null))
                return LinkedItem.Private(kind);

            return !link.IsImage && item.File == AttachmentDisplay.Image ? item with { File = AttachmentDisplay.Browser } : item;
        }
    }
}
