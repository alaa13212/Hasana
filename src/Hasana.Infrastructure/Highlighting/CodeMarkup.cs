using System.Net;
using System.Text;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Highlighting;

/// <summary>The HTML of lines of code and text.</summary>
internal static class CodeMarkup
{
    private const string COLOUR_CLASS_PREFIX = "code-";
    private const string LINE_END = "</span></div>";
    private const string LINES_END = "</div>";

    /// <summary>The lines of <paramref name="text" />, whatever ends each; the end of the last starts no further line.</summary>
    public static IReadOnlyList<string> LinesOf(string text)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        return lines.Length > 1 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /// <summary>The inside of a code block with <paramref name="lines" /> and the coloured parts of each.</summary>
    public static string BlockOf(IReadOnlyList<string> lines, IReadOnlyList<IReadOnlyList<CodeSpan>> spans)
    {
        StringBuilder html = new();
        for (int i = 0; i < lines.Count; i++)
        {
            Append(html, new Line(lines[i], spans[i]));
            html.Append('\n');
        }

        return html.ToString();
    }

    /// <summary>Numbered lines of code, left to right, with the coloured parts of each in <paramref name="spans" />; without colours when that is null.</summary>
    public static string NumberedCode(IReadOnlyList<string> lines, IReadOnlyList<IReadOnlyList<CodeSpan>>? spans)
    {
        StringBuilder html = new("<div class=\"text-lines is-code\" dir=\"ltr\">");
        for (int i = 0; i < lines.Count; i++)
            AppendNumbered(html, new Line(lines[i], spans?[i], i + 1));

        return html.Append(LINES_END).ToString();
    }

    /// <summary>
    ///     Numbered lines of plain text or Markdown, each in the direction of its own words, with the coloured parts of each in
    ///     <paramref name="spans" />; a line without words follows the one before it.
    /// </summary>
    public static string NumberedText(IReadOnlyList<string> lines, IReadOnlyList<IReadOnlyList<CodeSpan>>? spans = null)
    {
        TextDirection direction = WordTally.Of(string.Join(' ', lines)).Direction ?? TextDirection.Ltr;
        StringBuilder html = new($"<div class=\"text-lines\" dir=\"{direction.ToHtmlDirection()}\">");
        for (int i = 0; i < lines.Count; i++)
        {
            direction = WordTally.Of(lines[i]).Direction ?? direction;
            AppendNumbered(html, new Line(lines[i], spans?[i], i + 1, direction));
        }

        return html.Append(LINES_END).ToString();
    }

    private static void AppendNumbered(StringBuilder html, Line line)
    {
        html.Append("<div data-line=").Append(line.Number.ToInvariantString()).Append("><span");
        if (line.Direction is { } direction)
            html.Append(" dir=").Append(direction.ToHtmlDirection());

        html.Append('>');
        Append(html, line);
        html.Append(LINE_END);
    }

    private static void Append(StringBuilder html, Line line)
    {
        int written = 0;
        foreach (CodeSpan span in line.Spans ?? [])
        {
            html.Append(WebUtility.HtmlEncode(line.Text[written..span.Start]));
            html.Append("<span class=").Append(COLOUR_CLASS_PREFIX).Append(span.Colour.ToString().ToLowerInvariant()).Append('>');
            html.Append(WebUtility.HtmlEncode(line.Text[span.Start..span.End])).Append("</span>");
            written = span.End;
        }

        html.Append(WebUtility.HtmlEncode(line.Text[written..]));
    }

    private readonly record struct Line(string Text, IReadOnlyList<CodeSpan>? Spans, int Number = 0, TextDirection? Direction = null);
}
