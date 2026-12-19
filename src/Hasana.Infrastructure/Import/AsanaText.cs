using System.Text;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the plain text Asana keeps into the Markdown Hasana stores, which shows it as it was written.</summary>
internal static partial class AsanaText
{
    private const string SPECIAL = "\\`*_[]<>#~|";

    /// <summary><paramref name="text" /> with its special characters escaped and its line breaks kept, cut to <paramref name="maxLength" />; empty for no text.</summary>
    public static string ToMarkdown(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string[] paragraphs = Paragraphs().Split(text.Replace("\r\n", "\n").Trim());
        string markdown = string.Join("\n\n", paragraphs.Select(paragraph => string.Join("\\\n", paragraph.Split('\n').Select(Escape))));
        return markdown.CutTo(maxLength);
    }

    [GeneratedRegex("\n{2,}")]
    private static partial Regex Paragraphs();

    private static string Escape(string line)
    {
        StringBuilder escaped = new();
        foreach (char character in line)
        {
            if (SPECIAL.Contains(character))
                escaped.Append('\\');

            escaped.Append(character);
        }

        return escaped.ToString();
    }
}
