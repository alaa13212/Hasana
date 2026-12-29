using System.Text.RegularExpressions;
using Hasana.Application.Extensions;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Import;

/// <summary>Cuts a text in Markdown, closing the code, the emphasis and the link it is cut in and leaving out the Mention, attachment or address that would be cut in two.</summary>
internal sealed partial class MarkdownCut
{
    private const char ESCAPE = '\\';

    private readonly string _markdown;

    private readonly MarkdownDocument _document;

    /// <summary>What may be cut in two, the inner ones first.</summary>
    private readonly List<Inline> _inlines;

    private readonly List<SourceSpan> _code;

    private MarkdownCut(string markdown)
    {
        _markdown = markdown;
        _document = markdown.ParseMarkdown();
        _inlines = _document.Descendants<Inline>().Where(inline => inline is LinkInline or AutolinkInline or CodeInline or EmphasisInline).OrderByDescending(inline => inline.Span.Start).ToList();
        _code = [.. _inlines.OfType<CodeInline>().Select(code => code.Span), .. _document.Descendants<CodeBlock>().Select(code => code.Span)];
    }

    /// <summary>The start of <paramref name="markdown" />, at most <paramref name="maxLength" /> characters long; its words without their formatting when no word fits with it.</summary>
    public static string Of(string markdown, int maxLength)
    {
        MarkdownCut cut = new(markdown);
        string text = cut.To(maxLength);
        if (text.ParseMarkdown().HasWordsBesides([]))
            return text;

        string words = cut._document.PlainText().ToMarkdownLine().CutTo(maxLength);
        return IsEscapeLast(words, words.Length) ? words[..^1] : words;
    }

    private string To(int maxLength)
    {
        int end = maxLength;
        while (end > 0)
        {
            (int kept, string close, int closed) = EndAt(end);
            if (kept + close.Length <= maxLength)
                return _markdown[..kept] + close;

            end = Math.Max(maxLength - close.Length, closed);
        }

        return string.Empty;
    }

    /// <summary>Where the text may end, at <paramref name="end" /> or before it, what closes it there, and where the innermost part closed there starts.</summary>
    private (int Kept, string Close, int Closed) EndAt(int end)
    {
        Match? halved = Whole().Matches(_markdown).TakeWhile(whole => whole.Index < end).LastOrDefault(whole => whole.Index + whole.Length > end);
        int kept = Settled(halved?.Index ?? end);
        string close = string.Empty;
        int closed = 0;
        foreach (Inline inline in _inlines)
        {
            if (inline.Span.Start >= kept || inline.Span.End < kept)
                continue;

            (int start, int stop, string mark) = InsideOf(inline);
            if (kept <= start || start >= stop)
            {
                kept = Settled(inline.Span.Start);
                close = string.Empty;
                continue;
            }

            kept = Math.Min(kept, stop);
            while (inline is CodeInline code && mark[0] == code.Delimiter && _markdown[kept - 1] == code.Delimiter)
                kept--;

            closed = close.Length == 0 ? inline.Span.Start : closed;
            close += mark;
        }

        if (_document.OfType<FencedCodeBlock>().FirstOrDefault(fenced => fenced.Span.Start < kept && fenced.Span.End >= kept) is not { } block)
            return (kept, close, closed);

        string fence = "\n" + new string(block.FencedChar, block.OpeningFencedCharCount);
        return kept > block.Span.Start + fence.Length ? (kept, fence, block.Span.Start) : (Settled(block.Span.Start), string.Empty, 0);
    }

    /// <summary>Where what <paramref name="inline" /> holds starts and stops, and what closes it; nothing between the two for one that is kept whole.</summary>
    private (int Start, int Stop, string Mark) InsideOf(Inline inline)
    {
        int start = inline.Span.Start;
        int end = inline.Span.End + 1;
        switch (inline)
        {
            case EmphasisInline emphasis:
                return (start + emphasis.DelimiterCount, end - emphasis.DelimiterCount, new string(emphasis.DelimiterChar, emphasis.DelimiterCount));
            case CodeInline code:
                string padding = _markdown[start + code.DelimiterCount] == ' ' ? " " : string.Empty;
                return (start + code.DelimiterCount + padding.Length, end - code.DelimiterCount - padding.Length, padding + new string(code.Delimiter, code.DelimiterCount));
            case LinkInline { IsImage: false, LastChild: { } last } link when !MentionLink.TryParseKind(link.Url, out _):
                int stop = last.Span.End + 1;
                return (start + 1, stop, _markdown[stop..end]);
            default:
                return (start, start, string.Empty);
        }
    }

    /// <summary><paramref name="end" />, or the place before it that leaves no white space, half a character or lone escape at the end.</summary>
    private int Settled(int end)
    {
        while (end > 0 && (char.IsWhiteSpace(_markdown[end - 1]) || char.IsHighSurrogate(_markdown[end - 1]) || (IsEscapeLast(_markdown, end) && !_code.Any(span => span.Start < end && span.End >= end))))
            end--;

        return end;
    }

    /// <summary>Whether the last character of <paramref name="text" /> before <paramref name="end" /> escapes the one after it.</summary>
    private static bool IsEscapeLast(string text, int end)
    {
        int start = end;
        while (start > 0 && text[start - 1] == ESCAPE)
            start--;

        return (end - start) % 2 == 1;
    }

    /// <summary>A Mention, an attachment shown or linked to, or an address of Asana.</summary>
    [GeneratedRegex(@"(?:(?<=(?<!\\)(?:\\\\)*)!)?\[\]\(hasana:[^)]*\)|https?://app\.asana\.com/(?:(?!!\[)[^\s\[])*")]
    private static partial Regex Whole();
}
