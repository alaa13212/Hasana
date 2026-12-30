using System.Text;
using Hasana.Application.Extensions;
using Hasana.Application.RichText;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for Markdown text: its syntax tree, its mentions and its HTML.</summary>
internal static class MarkdownExtensions
{
    private const char ESCAPE = '\\';

    private static readonly MarkdownPipeline PIPELINE = new MarkdownPipelineBuilder()
        .UseStoredSyntax()
        .Use<MentionExtension>()
        .Use<IsolationExtension>()
        .Use<ColouredCodeExtension>()
        .Build();

    /// <summary>The person, task, team, project and portfolio links of <paramref name="markdown" />, each once, in the order they first appear.</summary>
    public static IReadOnlyList<MentionLink> Mentions(this string markdown, CancellationToken cancellationToken = default) => markdown.ParseMarkdown(cancellationToken).Mentions();

    /// <summary>The person, task, team, project and portfolio links of the document, each once, in the order they first appear.</summary>
    public static IReadOnlyList<MentionLink> Mentions(this MarkdownDocument document)
    {
        HashSet<MentionLink> seen = new();
        List<MentionLink> mentions = new();
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => !link.IsImage))
        {
            if (MentionLink.TryParse(link.Url, out MentionLink mention) && mention.Kind != MentionKind.Attachment && seen.Add(mention))
                mentions.Add(mention);
        }

        return mentions;
    }

    /// <summary>Whether a reader sees anything in the document besides showing or linking the files of <paramref name="fileIds" />.</summary>
    public static bool HasWordsBesides(this MarkdownDocument document, IReadOnlyCollection<long> fileIds)
    {
        HashSet<MarkdownObject> own = new();
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (MentionLink.TryParse(link.Url, out MentionLink target) && target.Kind == MentionKind.Attachment && fileIds.Contains(target.Id))
                own.UnionWith(link.Descendants().Prepend(link));
        }

        return document.Descendants().Where(node => !own.Contains(node))
            .Any(node => (node is LinkInline link && MentionLink.TryParseKind(link.Url, out _)) || node.OwnText().HasVisibleCharacter());
    }

    /// <summary>The ids of the attachments the document links to or shows, each once.</summary>
    public static long[] AttachmentIds(this MarkdownDocument document) => document.Descendants<LinkInline>().AttachmentIds();

    /// <summary>The ids of the attachments the document shows as pictures, each once.</summary>
    public static long[] PictureIds(this MarkdownDocument document) => document.Descendants<LinkInline>().Where(link => link.IsImage).AttachmentIds();

    /// <summary>The code blocks of the document that name their language.</summary>
    public static IReadOnlyList<FencedCodeBlock> CodeWithLanguage(this MarkdownDocument document) =>
        document.Descendants<FencedCodeBlock>().Where(block => !string.IsNullOrEmpty(block.Info)).ToList();

    /// <summary>
    ///     The document as HTML. A mention in <paramref name="items" /> shows that item, any other shows an empty private element of its
    ///     kind, never its bracket text. A link with another address that <see cref="LinkAddress" /> does not open
    ///     shows only its bracket text. An image from another site shows as a link. Every block has the direction <see cref="DocumentDirections" /> gives it.
    /// </summary>
    public static string ToHtml(this MarkdownDocument document, IReadOnlyDictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken = default)
    {
        Mentioned mentioned = new(items);
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            Settle(link, mentioned);
        }

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().Where(autolink => !autolink.IsEmail && !LinkAddress.HasOpenedScheme(autolink.Url)).ToList())
            autolink.ReplaceBy(new LiteralInline(autolink.Url));

        DocumentDirections.Write(document, cancellationToken);
        using StoppableWriter html = new(cancellationToken);
        HtmlRenderer renderer = new(html);
        PIPELINE.Setup(renderer);
        renderer.Render(document);
        return html.ToString();
    }

    /// <summary>
    ///     The text of <paramref name="markdown" /> as written, with every Hasana link replaced by the text of its item in
    ///     <paramref name="names" />, with the size its address carries, or, for a private item, by the mark of its kind, and every link definition that holds a Hasana address
    ///     left out. <paramref name="document" /> is the syntax tree of <paramref name="markdown" />.
    /// </summary>
    public static string NameMentions(this MarkdownDocument document, string markdown, MentionNames names)
    {
        Mentioned mentioned = new(names.Items);
        return document.ReplaceMentions(markdown, (kind, link) =>
        {
            LinkedItem item = mentioned.Show(kind, link);
            return item.PrivateKind is null ? names.Marks.NameStart + item.Text + names.Marks.NameEnd + MentionLink.QueryOf(MentionLink.SizeIn(link.Url)) : names.Marks.Of(kind);
        });
    }

    /// <summary>
    ///     <paramref name="markdown" /> with every Hasana link written as an inline link or image of its address around the text
    ///     <paramref name="textOf" /> answers, so it has no title, and every link definition that holds a Hasana address left out.
    /// </summary>
    public static string RewriteMentions(this MarkdownDocument document, string markdown, MentionText textOf) =>
        ReplaceSpans(markdown, document.RewrittenMentions(textOf));

    /// <summary>
    ///     <paramref name="markdown" /> with every Hasana link of an item <paramref name="mentions" /> holds written as an inline link of its
    ///     address around its current text, and every other one replaced by the private words of its kind, so its address is not told.
    /// </summary>
    public static string ShowMentions(this MarkdownDocument document, string markdown, ReaderMentions mentions) =>
        document.ReplaceMentions(markdown, (kind, link) => link.ItemOf(kind, mentions.Items).PrivateKind is null
            ? $"{(link.IsImage ? "!" : string.Empty)}[{mentions.TextOf(kind, link).EscapeMarkdownLinkText()}]({AddressOf(kind, link)})"
            : mentions.PrivateWordsOf(kind));

    /// <summary><paramref name="markdown" /> as it is stored: no Hasana link keeps the text in its brackets or a title, and a checklist is a plain list.</summary>
    public static string ToStoredMarkdown(this string markdown, CancellationToken cancellationToken = default)
    {
        MarkdownDocument document = markdown.ParseMarkdown(cancellationToken);
        string stored = document.ToStoredMarkdown(markdown);
        return document.IsReadAsPlainText() && stored != markdown ? stored.ToStoredMarkdown(cancellationToken) : stored;
    }

    /// <summary><paramref name="markdown" />, as it is stored, without the attachments it links to or shows.</summary>
    public static string WithoutAttachments(this string markdown, CancellationToken cancellationToken = default) => markdown.ParseMarkdown(cancellationToken).ReplaceMentions(markdown, (kind, link) =>
        kind == MentionKind.Attachment ? string.Empty : $"[]({AddressOf(kind, link)})");

    /// <summary>
    ///     What is stored of <paramref name="markdown" /> without its links to anything in Hasana, attachments among them, and the words in it. Text in which taking them out makes
    ///     new ones keeps every opening bracket as text, so it has no links at all, and text that takes more than <paramref name="work" /> is a block of code.
    /// </summary>
    public static StoredText WithoutHasanaLinks(this string markdown, ParseWork work)
    {
        MarkdownDocument document = markdown.ParseMarkdown(work);
        string left = document.ReplaceMentions(markdown, (_, _) => string.Empty);
        if (left != markdown)
            document = left.ParseMarkdown(work);

        string stored = document.ToStoredMarkdown(left);
        if (stored != left)
            document = stored.ParseMarkdown(work);

        if (document.MentionReplacements((_, _) => string.Empty).Count > 0)
        {
            stored = stored.EscapeOpeningBrackets();
            document = stored.ParseMarkdown(work);
        }

        return work.IsOver ? StoredText.OfRead(markdown.ToCodeBlock(), markdown) : StoredText.OfRead(stored, document.PlainText());
    }

    /// <summary>
    ///     <paramref name="markdown" />, as it is stored, with each attachment it shows or links to, by its id among <paramref name="replacements" />, replaced by the one with the
    ///     id it has there, or left out where that is null.
    /// </summary>
    public static string ReplaceAttachments(this string markdown, IReadOnlyDictionary<long, long?> replacements, CancellationToken cancellationToken = default) => markdown.ParseMarkdown(cancellationToken).ReplaceMentions(markdown, (kind, link) =>
    {
        MentionLink target = TargetOf(kind, link);
        if (kind != MentionKind.Attachment || !replacements.TryGetValue(target.Id, out long? replacement))
            return StoredLink(link, target);

        return replacement is { } id ? StoredLink(link, target with { Id = id }) : string.Empty;
    });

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

    /// <summary>Whether <paramref name="inline" /> is part of the words of a link.</summary>
    public static bool IsInLink(this Inline inline)
    {
        ContainerInline? holder = inline.Parent;
        while (holder is not null and not LinkInline)
            holder = holder.Parent;

        return holder is not null;
    }

    /// <summary>What the link shows of an item in <paramref name="items" />; a private item when it shows none.</summary>
    public static LinkedItem ItemOf(this LinkInline link, MentionKind kind, IReadOnlyDictionary<MentionLink, LinkedItem> items) => new Mentioned(items).Show(kind, link);

    private static long[] AttachmentIds(this IEnumerable<LinkInline> links) => links
        .Select(link => MentionLink.TryParse(link.Url, out MentionLink target) && target.Kind == MentionKind.Attachment ? target.Id : 0)
        .Where(id => id > 0)
        .Distinct()
        .ToArray();

    private static string AddressOf(MentionKind kind, LinkInline link) => AddressOf(TargetOf(kind, link), link);

    /// <summary>The address of <paramref name="target" /> with the size that of <paramref name="link" /> carries.</summary>
    private static string AddressOf(MentionLink target, LinkInline link) => target.ToAddress() + MentionLink.QueryOf(MentionLink.SizeIn(link.Url));

    /// <summary>The item of <paramref name="kind" /> the link names; one without an id when its address is malformed.</summary>
    private static MentionLink TargetOf(MentionKind kind, LinkInline link) => MentionLink.TryParse(link.Url, out MentionLink target) ? target : new MentionLink(kind, 0);

    /// <summary><paramref name="link" /> as it is stored, naming <paramref name="target" />.</summary>
    private static string StoredLink(LinkInline link, MentionLink target) => $"{(link.IsImage ? "!" : string.Empty)}[]({AddressOf(target, link)})";

    /// <summary><paramref name="markdown" />, whose syntax tree the document is, with its checklists as plain lists and no text or title in its Hasana links.</summary>
    private static string ToStoredMarkdown(this MarkdownDocument document, string markdown) =>
        ReplaceSpans(markdown, [.. document.PlainListItems(markdown), .. document.RewrittenMentions((_, _) => string.Empty)]);

    private static List<SpanReplacement> RewrittenMentions(this MarkdownDocument document, MentionText textOf) =>
        document.MentionReplacements((kind, link) => $"{(link.IsImage ? "!" : string.Empty)}[{textOf(kind, link)}]({AddressOf(kind, link)})");

    private static string ReplaceMentions(this MarkdownDocument document, string markdown, MentionText replacementOf) => ReplaceSpans(markdown, document.MentionReplacements(replacementOf));

    /// <summary>What leaves out the boxes of the document's checklists and keeps the words after each one words.</summary>
    private static List<SpanReplacement> PlainListItems(this MarkdownDocument document, string markdown)
    {
        List<SpanReplacement> found = new();
        foreach (ListItemBlock item in document.Descendants<ListItemBlock>())
        {
            if (item.FirstOrDefault() is not (ParagraphBlock or HeadingBlock { IsSetext: true }) || item[0].Span is not { Length: > 0 } span)
                continue;

            string text = markdown.Substring(span.Start, span.Length);
            if (ChecklistMarks.IsOnlyBoxes(text))
            {
                found.AddRange(item.EmptyBullet(markdown));
                continue;
            }

            int length = ChecklistMarks.LengthIn(text);
            if (length == 0)
                continue;

            found.Add(new SpanReplacement(new SourceSpan(span.Start, span.Start + length - 1), string.Empty));
            if (ChecklistMarks.EscapeIndexIn(text[length..]) is not { } index)
                continue;

            int escaped = span.Start + length + index;
            found.Add(new SpanReplacement(new SourceSpan(escaped, escaped), $"{ESCAPE}{markdown[escaped]}"));
        }

        return found;
    }

    /// <summary>
    ///     What leaves <paramref name="item" />, whose text is only boxes, an empty bullet: a blank line before it when it starts a list right under
    ///     other text, which Markdown would otherwise read it into, and none between it and what else it holds, which would otherwise leave it.
    /// </summary>
    private static IEnumerable<SpanReplacement> EmptyBullet(this ListItemBlock item, string markdown)
    {
        ListBlock list = (ListBlock)item.Parent!;
        int place = list.Parent!.IndexOf(list);
        if (list[0] == item && place > 0 && list.Parent[place - 1] is ParagraphBlock or ContainerBlock)
        {
            int bullet = item.Span.Start;
            int line = LineStart(markdown, bullet);
            if (line > 0 && !string.IsNullOrWhiteSpace(markdown[LineStart(markdown, line - 1)..line].Replace('>', ' ')))
                yield return new SpanReplacement(new SourceSpan(bullet, bullet), $"\n{markdown[line..bullet]}{markdown[bullet]}");
        }

        SourceSpan boxes = item[0].Span;
        yield return new SpanReplacement(boxes, string.Empty);

        if (item.Count == 1)
            yield break;

        int next = markdown.IndexOf('\n', boxes.End) + 1;
        int rest = LineStart(markdown, item[1].Span.Start);
        if (rest > next)
            yield return new SpanReplacement(new SourceSpan(next, rest - 1), string.Empty);
    }

    private static int LineStart(string markdown, int position) => position == 0 ? 0 : markdown.LastIndexOf('\n', position - 1) + 1;

    private static List<SpanReplacement> MentionReplacements(this MarkdownDocument document, MentionText replacementOf)
    {
        List<SpanReplacement> found = new();
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (MentionLink.TryParseKind(link.Url, out MentionKind kind))
                found.Add(new SpanReplacement(link.Span, replacementOf(kind, link)));
        }

        foreach (LinkReferenceDefinition definition in document.Descendants<LinkReferenceDefinition>().Where(definition => MentionLink.HoldsAddress(definition.Url) && !LinkAddress.HasOpenedScheme(definition.Url)))
            found.Add(new SpanReplacement(definition.Span, string.Empty));

        return found;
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

    /// <summary><paramref name="markdown" /> with each of <paramref name="found" /> in place, except one that starts inside another.</summary>
    private static string ReplaceSpans(string markdown, List<SpanReplacement> found)
    {
        StringBuilder text = new(markdown.Length);
        int position = 0;
        foreach (SpanReplacement replacement in Outermost(found))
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
            link.ReplaceBy(new MentionInline(kind, mentioned.Show(kind, link)), false);
            return;
        }

        if (!LinkAddress.HasOpenedScheme(link.Url))
            KeepOnlyText(link);
        else
            link.IsImage = false;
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
        /// <summary>What the link shows: only an attached file is written as an image, and a picture or audio written as a link stays one.</summary>
        public LinkedItem Show(MentionKind kind, LinkInline link)
        {
            if (!MentionLink.TryParse(link.Url, out MentionLink target) || !Items.TryGetValue(target, out LinkedItem item) || (link.IsImage && item.File is null))
                return LinkedItem.Private(kind);

            if (!link.IsImage && item.File is AttachmentDisplay.Image or AttachmentDisplay.Audio)
                return item with { File = AttachmentDisplay.Browser };

            return item with { Size = MentionLink.SizeIn(link.Url) ?? MentionLink.DEFAULT_SIZE };
        }
    }

    /// <summary>The text that stands in a document for the characters of <paramref name="Span" />.</summary>
    private readonly record struct SpanReplacement(SourceSpan Span, string Text);
}
