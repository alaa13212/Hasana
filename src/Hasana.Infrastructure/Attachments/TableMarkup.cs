using System.Net;
using System.Text;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The HTML of the rows of a CSV or TSV file.</summary>
internal static class TableMarkup
{
    /// <summary>
    ///     A table of <paramref name="rows" />, the first its header and the others numbered, each <paramref name="width" /> values wide. Each value has
    ///     the direction of its own words, and the table that of all of them.
    /// </summary>
    public static string Of(IReadOnlyList<IReadOnlyList<string>> rows, int width)
    {
        TextDirection direction = WordTally.Of(string.Join(' ', rows.SelectMany(row => row))).Direction ?? TextDirection.Ltr;
        StringBuilder html = new($"<table class=\"text-table\" dir=\"{direction.ToHtmlDirection()}\"><thead><tr><td></td>");
        AppendValues(html, new Values(rows[0], "th scope=col", "th", width));
        html.Append("</tr></thead><tbody>");
        for (int i = 1; i < rows.Count; i++)
        {
            html.Append("<tr><th scope=row>").Append(i.ToInvariantString()).Append("</th>");
            AppendValues(html, new Values(rows[i], "td", "td", width));
            html.Append("</tr>");
        }

        return html.Append("</tbody></table>").ToString();
    }

    private static void AppendValues(StringBuilder html, Values values)
    {
        for (int i = 0; i < values.Count; i++)
        {
            string value = i < values.Row.Count ? values.Row[i] : string.Empty;
            html.Append('<').Append(values.Opening);
            if (WordTally.Of(value).Direction is { } direction)
                html.Append(" dir=").Append(direction.ToHtmlDirection());

            html.Append('>').Append(WebUtility.HtmlEncode(value)).Append("</").Append(values.Tag).Append('>');
        }
    }

    /// <summary>The values of a row, how they are written, and how many every row has.</summary>
    private readonly record struct Values(IReadOnlyList<string> Row, string Opening, string Tag, int Count);
}
