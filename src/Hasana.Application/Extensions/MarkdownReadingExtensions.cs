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
        .UsePreciseSourceLocation();

    /// <summary>
    ///     The syntax tree of <paramref name="markdown" /> as CommonMark with tables and strikethrough, with raw HTML read as text. One nested too deep is
    ///     read as plain text, with only the Hasana links in it as links.
    /// </summary>
    public static MarkdownDocument ParseMarkdown(this string markdown) => PIPELINE.Read(markdown);

    /// <summary>As <see cref="ParseMarkdown" />, read by <paramref name="pipeline" />, which has <see cref="UseStoredSyntax" />.</summary>
    public static MarkdownDocument Read(this MarkdownPipeline pipeline, string markdown, MarkdownParserContext? context = null)
    {
        try
        {
            MarkdownDocument document = Markdown.Parse(markdown, pipeline, context);
            return NestingLimit.IsOver(document) ? PlainDocument.Of(markdown) : document;
        }
        catch (ArgumentException)
        {
            return PlainDocument.Of(markdown);
        }
    }

    /// <summary>Whether <paramref name="document" /> was nested too deep and so read as plain text.</summary>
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

    /// <summary>How many characters a reader sees in <paramref name="markdown" />, those in Mentions included; white space in a row, line breaks among it, counts as one.</summary>
    public static int VisibleLength(this string markdown) =>
        string.Join(' ', markdown.ParseMarkdown().PlainText(isMentionKept: true).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Length;
}
