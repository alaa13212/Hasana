using System.Net;
using System.Text;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Application.Extensions;

/// <summary>Reads Rich text: its syntax tree and the text a reader sees in it.</summary>
public static class MarkdownReadingExtensions
{
    private static readonly MarkdownPipeline PIPELINE = new MarkdownPipelineBuilder().UseStoredSyntax().Build();

    /// <summary>Has <paramref name="pipeline" /> read what Rich text is stored as: CommonMark with tables, held to a limit, and strikethrough, with raw HTML read as text.</summary>
    public static MarkdownPipelineBuilder UseStoredSyntax(this MarkdownPipelineBuilder pipeline) => pipeline
        .DisableHtml()
        .UsePipeTables()
        .Use<TableLimitExtension>()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .Use<WorkLimitExtension>()
        .UsePreciseSourceLocation();

    /// <summary>
    ///     The syntax tree of <paramref name="markdown" /> as CommonMark with tables and strikethrough, with raw HTML read as text. One nested too deep, or
    ///     that takes more work than a text of a person may, is read as plain text, with only the Hasana links in it as links.
    /// </summary>
    public static MarkdownDocument ParseMarkdown(this string markdown, CancellationToken cancellationToken = default) => markdown.ParseMarkdown(ParseWork.Limited(cancellationToken));

    /// <summary>As <see cref="ParseMarkdown(string, CancellationToken)" />, with <paramref name="work" /> as the limit.</summary>
    public static MarkdownDocument ParseMarkdown(this string markdown, ParseWork work)
    {
        try
        {
            work.Check();
            MarkdownDocument document = Markdown.Parse(markdown, PIPELINE, work.CreateContext());
            if (!NestingLimit.IsOver(document, work))
                return document;
        }
        catch (Exception failure) when (failure is ArgumentException or TextTooTangledException)
        {
        }

        return PlainDocument.Of(markdown, work);
    }

    /// <summary>Whether <paramref name="document" /> was nested too deep or took too much work and so was read as plain text.</summary>
    public static bool IsReadAsPlainText(this MarkdownDocument document) => PlainDocument.Is(document);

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
            text.Append(node.OwnText());

        return text.ToString();
    }

    /// <summary>The text a reader sees of <paramref name="node" /> itself, without that of the parts in it.</summary>
    public static string OwnText(this MarkdownObject node) => node switch
    {
        LeafBlock { Inline: null } block => $" {block.Lines} ",
        LeafBlock or LineBreakInline => " ",
        LiteralInline literal => literal.Content.ToString(),
        CodeInline code => code.Content,
        AutolinkInline autolink when !MentionLink.TryParse(autolink.Url, out _) => autolink.Url,
        HtmlEntityInline entity => entity.Transcoded.ToString(),
        _ => string.Empty,
    };

    /// <summary>The words a reader sees in <paramref name="markdown" /> as one paragraph of HTML; empty when there are none.</summary>
    public static string ToPlainHtml(this string markdown) =>
        string.IsNullOrWhiteSpace(markdown) ? string.Empty : $"<p dir=\"auto\">{WebUtility.HtmlEncode(markdown.ParseMarkdown().PlainText(isMentionKept: true).Trim())}</p>";

    /// <summary>How many characters <paramref name="markdown" />, as a person sends it, has besides the names in its Mentions.</summary>
    public static int LengthWithoutNames(this string markdown) => PlainDocument.LengthWithoutNames(markdown);

    /// <summary>How many characters a reader sees in <paramref name="markdown" />, those in Mentions included; white space in a row, line breaks among it, counts as one.</summary>
    public static int VisibleLength(this string markdown) =>
        string.Join(' ', markdown.ParseMarkdown().PlainText(isMentionKept: true).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Length;
}
