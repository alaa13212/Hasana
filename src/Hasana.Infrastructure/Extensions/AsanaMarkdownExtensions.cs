using System.Text.RegularExpressions;
using Hasana.Application.Extensions;
using Hasana.Infrastructure.Import;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the Markdown an import makes of Asana's texts.</summary>
internal static partial class AsanaMarkdownExtensions
{
    /// <summary><paramref name="markdown" /> with each exclamation mark right before a Mention kept a character of the text.</summary>
    public static string KeepExclamationMarks(this string markdown) => PictureMark().Replace(markdown, @"\!");

    /// <summary>What <paramref name="pattern" /> matches in <paramref name="markdown" />, leaving out what starts in code.</summary>
    public static IEnumerable<Match> MatchesOutsideCode(this string markdown, Regex pattern)
    {
        IReadOnlyList<SourceSpan> code = markdown.CodeSpans();
        return pattern.Matches(markdown).Where(match => !code.Any(span => span.Holds(match)));
    }

    /// <summary><paramref name="markdown" /> with what <paramref name="pattern" /> matches replaced as <paramref name="replacementOf" /> answers, leaving what starts in code as it is.</summary>
    public static string ReplaceOutsideCode(this string markdown, Regex pattern, MatchEvaluator replacementOf)
    {
        IReadOnlyList<SourceSpan> code = markdown.CodeSpans();
        return pattern.Replace(markdown, match => code.Any(span => span.Holds(match)) ? match.Value : replacementOf(match));
    }

    /// <summary><paramref name="markdown" /> as <see cref="MarkdownCut" /> cuts it when it is longer than <paramref name="maxLength" />, and whether it was cut.</summary>
    public static (string Text, bool IsCut) CutMarkdown(this string markdown, int maxLength) => markdown.Length <= maxLength ? (markdown, false) : (MarkdownCut.Of(markdown, maxLength), true);

    /// <summary><paramref name="markdown" /> as <see cref="CutMarkdown" /> leaves it.</summary>
    public static string CutMarkdownTo(this string markdown, int maxLength) => markdown.CutMarkdown(maxLength).Text;

    /// <summary>Where code stands in <paramref name="markdown" />.</summary>
    private static List<SourceSpan> CodeSpans(this string markdown)
    {
        if (!markdown.Contains('`'))
            return [];

        MarkdownDocument document = markdown.ParseMarkdown();
        return [.. document.Descendants<CodeInline>().Select(code => code.Span), .. document.Descendants<CodeBlock>().Select(code => code.Span)];
    }

    private static bool Holds(this SourceSpan span, Match match) => match.Index >= span.Start && match.Index <= span.End;

    /// <summary>An exclamation mark, not escaped, that makes a picture of the Mention after it.</summary>
    [GeneratedRegex(@"(?<=(?<!\\)(?:\\\\)*)!(?=\[\]\(hasana:(?!attachment/))")]
    private static partial Regex PictureMark();
}
