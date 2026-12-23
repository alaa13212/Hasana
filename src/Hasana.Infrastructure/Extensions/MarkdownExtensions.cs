using System.Text;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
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
        .Use<IsolationExtension>()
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
    ///     The text a reader sees in the document: its words, code and link labels, without a mention or an inline attachment unless
    ///     <paramref name="isMentionKept" />. Removes from the document the links it leaves out.
    /// </summary>
    public static string PlainText(this MarkdownDocument document, bool isMentionKept = false)
    {
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => !isMentionKept && MentionLink.TryParse(link.Url, out _)).ToList())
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

    /// <summary>Whether <paramref name="markdown" /> says anything besides showing or linking the files of <paramref name="fileIds" />.</summary>
    public static bool HasWordsBesides(this string markdown, IReadOnlyCollection<long> fileIds)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
        {
            if (MentionLink.TryParse(link.Url, out MentionLink target) && target.Kind == MentionKind.Attachment && fileIds.Contains(target.Id))
                link.Remove();
        }

        return document.Descendants<LinkInline>().Any(link => MentionLink.TryParseKind(link.Url, out _))
               || !string.IsNullOrWhiteSpace(document.PlainText(isMentionKept: true));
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
    ///     shows only its bracket text. An image from another site shows as a link. Every block has the direction <see cref="DocumentDirections" /> gives it.
    /// </summary>
    public static string ToHtml(this MarkdownDocument document, IReadOnlyDictionary<MentionLink, LinkedItem> items)
    {
        Mentioned mentioned = new(items);
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
            Settle(link, mentioned);

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().Where(autolink => !autolink.IsEmail && !HasAllowedScheme(autolink.Url)).ToList())
            autolink.ReplaceBy(new LiteralInline(autolink.Url));

        DocumentDirections.Write(document);
        return Markdown.ToHtml(document, PIPELINE);
    }

    /// <summary>
    ///     The text of <paramref name="markdown" /> as written, with every Hasana link replaced by the text of its item in
    ///     <paramref name="names" /> or, for a private item, by the mark of its kind, and every link definition that holds a Hasana address
    ///     left out. <paramref name="document" /> is the syntax tree of <paramref name="markdown" />.
    /// </summary>
    public static string NameMentions(this MarkdownDocument document, string markdown, MentionNames names)
    {
        Mentioned mentioned = new(names.Items);
        return document.ReplaceMentions(markdown, (kind, link) =>
        {
            LinkedItem item = mentioned.Show(kind, link);
            return item.PrivateKind is null ? names.Marks.NameStart + item.Text + names.Marks.NameEnd : names.Marks.Of(kind);
        });
    }

    /// <summary>
    ///     <paramref name="markdown" /> with every Hasana link written as an inline link or image of its address around the text
    ///     <paramref name="textOf" /> answers, so it has no title, and every link definition that holds a Hasana address left out.
    /// </summary>
    public static string RewriteMentions(this MarkdownDocument document, string markdown, MentionText textOf) =>
        document.ReplaceMentions(markdown, (kind, link) => $"{(link.IsImage ? "!" : string.Empty)}[{textOf(kind, link)}]({AddressOf(kind, link)})");

    /// <summary>
    ///     <paramref name="markdown" /> with every Hasana link of an item <paramref name="mentions" /> holds written as an inline link of its
    ///     address around its current text, and every other one replaced by the private words of its kind, so its address is not told.
    /// </summary>
    public static string ShowMentions(this MarkdownDocument document, string markdown, ReaderMentions mentions) =>
        document.ReplaceMentions(markdown, (kind, link) => link.ItemOf(kind, mentions.Items).PrivateKind is null && MentionLink.TryParse(link.Url, out MentionLink target)
            ? $"{(link.IsImage ? "!" : string.Empty)}[{mentions.TextOf(kind, link).EscapeMarkdownLinkText()}]({target.ToAddress()})"
            : mentions.PrivateWordsOf(kind));

    /// <summary><paramref name="markdown" /> as it is stored: no Hasana link keeps the text in its brackets or a title.</summary>
    public static string WithoutMentionNames(this string markdown) => markdown.ParseMarkdown().RewriteMentions(markdown, (_, _) => string.Empty);

    /// <summary><paramref name="markdown" />, as it is stored, without the attachments it links to or shows.</summary>
    public static string WithoutAttachments(this string markdown) => markdown.ParseMarkdown().ReplaceMentions(markdown, (kind, link) =>
        kind == MentionKind.Attachment ? string.Empty : $"[]({AddressOf(kind, link)})");

    /// <summary>The plain text of the document, with every Hasana link reading as the text <paramref name="textOf" /> answers.</summary>
    public static string PlainTextNamed(this MarkdownDocument document, MentionText textOf)
    {
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
        {
            if (MentionLink.TryParseKind(link.Url, out MentionKind kind))
                link.ReplaceBy(new LiteralInline(textOf(kind, link)), false);
        }

        return document.PlainText(isMentionKept: true);
    }

    /// <summary>What the link shows of an item in <paramref name="items" />; a private item when it shows none.</summary>
    public static LinkedItem ItemOf(this LinkInline link, MentionKind kind, IReadOnlyDictionary<MentionLink, LinkedItem> items) => new Mentioned(items).Show(kind, link);

    private static string AddressOf(MentionKind kind, LinkInline link) =>
        (MentionLink.TryParse(link.Url, out MentionLink target) ? target : new MentionLink(kind, 0)).ToAddress();

    private static string ReplaceMentions(this MarkdownDocument document, string markdown, MentionText replacementOf)
    {
        List<SpanReplacement> found = new();
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (MentionLink.TryParseKind(link.Url, out MentionKind kind))
                found.Add(new SpanReplacement(link.Span, replacementOf(kind, link)));
        }

        foreach (LinkReferenceDefinition definition in document.Descendants<LinkReferenceDefinition>().Where(definition => MentionLink.HoldsAddress(definition.Url) && !HasAllowedScheme(definition.Url)))
            found.Add(new SpanReplacement(definition.Span, string.Empty));

        return ReplaceSpans(markdown, Outermost(found));
    }

    private static List<SpanReplacement> Outermost(List<SpanReplacement> found)
    {
        List<SpanReplacement> outermost = new();
        int lastEnd = -1;
        foreach (SpanReplacement replacement in found.OrderBy(item => item.Span.Start))
        {
            if (replacement.Span.Start <= lastEnd)
                continue;

            outermost.Add(replacement);
            lastEnd = replacement.Span.End;
        }

        return outermost;
    }

    private static string ReplaceSpans(string markdown, List<SpanReplacement> replacements)
    {
        StringBuilder text = new(markdown.Length);
        int position = 0;
        foreach (SpanReplacement replacement in replacements)
        {
            text.Append(markdown, position, replacement.Span.Start - position).Append(replacement.Text);
            position = replacement.Span.Start + replacement.Span.Length;
        }

        return text.Append(markdown, position, markdown.Length - position).ToString();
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

    /// <summary>The text that stands in a document for the characters of <paramref name="Span" />.</summary>
    private readonly record struct SpanReplacement(SourceSpan Span, string Text);
}
