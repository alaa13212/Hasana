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
        .Use<MentionExtension>()
        .Build();

    /// <summary>The syntax tree of <paramref name="markdown" /> as CommonMark with tables, strikethrough and task lists, with raw HTML read as text.</summary>
    public static MarkdownDocument ParseMarkdown(this string markdown) => Markdown.Parse(markdown, PIPELINE);

    /// <summary>The person, task, team, project and portfolio links of <paramref name="markdown" />, each once, in the order they first appear.</summary>
    public static IReadOnlyList<HasanaLink> Mentions(this string markdown) => markdown.ParseMarkdown().Mentions();

    /// <summary>The person, task, team, project and portfolio links of the document, each once, in the order they first appear.</summary>
    public static IReadOnlyList<HasanaLink> Mentions(this MarkdownDocument document)
    {
        List<HasanaLink> mentions = new();
        foreach (LinkInline link in document.Descendants<LinkInline>().Where(link => !link.IsImage))
        {
            if (HasanaLink.TryParse(link.Url, out HasanaLink mention) && mention.Kind != HasanaLinkKind.Attachment && !mentions.Contains(mention))
                mentions.Add(mention);
        }

        return mentions;
    }

    /// <summary>
    ///     The document as HTML. A <c>hasana:</c> link in <paramref name="items" /> shows that item; any link, autolink or image whose
    ///     address is unresolved or not https, http or mailto shows only its bracket text. An image from another site shows as a link
    ///     to it, so a reader's browser never fetches it on its own.
    /// </summary>
    public static string ToHtml(this MarkdownDocument document, IReadOnlyDictionary<HasanaLink, LinkedItem> items)
    {
        foreach (LinkInline link in document.Descendants<LinkInline>().ToList())
            Settle(link, items);

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>().Where(autolink => !autolink.IsEmail && !HasAllowedScheme(autolink.Url)).ToList())
            autolink.ReplaceBy(new LiteralInline(autolink.Url));

        return Markdown.ToHtml(document, PIPELINE);
    }

    private static void Settle(LinkInline link, IReadOnlyDictionary<HasanaLink, LinkedItem> items)
    {
        if (HasanaLink.TryParse(link.Url, out HasanaLink target))
        {
            if (!link.IsImage && items.TryGetValue(target, out LinkedItem item))
                link.ReplaceBy(new MentionInline(item), false);
            else
                KeepOnlyText(link);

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
}
