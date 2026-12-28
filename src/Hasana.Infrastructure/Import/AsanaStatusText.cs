using System.Text.RegularExpressions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What an Asana status update says, as the two text parts of a Hasana one in Markdown, uncut.</summary>
internal sealed partial record AsanaStatusText(string CurrentProgress, string NextSteps)
{
    private const string NEXT_STEPS = "next steps";

    /// <summary>The headings Asana's editor gives the sections of a status update, in lower case.</summary>
    private static readonly HashSet<string> HEADINGS = ["summary", "what we've accomplished", "what's blocked", NEXT_STEPS];

    /// <summary>
    ///     The parts of <paramref name="writing" />, its mentions of people as <see cref="AsanaText.ToMarkdown(AsanaWriting, IReadOnlyDictionary{string, long})" /> writes them. Each section
    ///     follows its heading, a line that holds one of Asana's headings alone or is wholly bold: what stands under Next steps is what is next, and all else is the current progress, each other
    ///     section with its heading in bold. One of Asana's headings with nothing under it and the lines of dashes between sections are left out.
    /// </summary>
    public static AsanaStatusText Of(AsanaWriting writing, IReadOnlyDictionary<string, long> people)
    {
        MarkedMentions marked = MarkedMentions.In(writing);
        List<string> current = new();
        List<string> next = new();
        string? heading = null;
        List<string> lines = new();
        Queue<AsanaHtmlLine> unread = new(AsanaHtmlLine.ListOf(writing.Html));
        foreach (string line in marked.Text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (Separator().IsMatch(line))
                continue;

            bool isBold = IsNextBold(unread, line.Trim());
            if (!isBold && !IsAsanaHeading(line))
            {
                lines.Add(line);
                continue;
            }

            Close();
            heading = line.Trim();
        }

        Close();
        return new AsanaStatusText(string.Join("\n\n", current), string.Join("\n\n", next));

        void Close()
        {
            string body = marked.Write(AsanaText.ToMarkdown(string.Join('\n', lines)), people);
            lines.Clear();
            if (heading is not null && KeyOf(heading) == NEXT_STEPS)
            {
                next.AddRange(body.NullIfBlank() is { } steps ? [steps] : []);
                return;
            }

            if (heading is not null && (body.Length > 0 || !IsAsanaHeading(heading)))
                current.Add($"**{AsanaText.ToMarkdown(heading)}**");

            if (body.Length > 0)
                current.Add(body);
        }
    }

    /// <summary>Whether the first of the <paramref name="unread" /> lines that reads <paramref name="line" /> is bold, taking it and those before it away; false, taking none, when none does.</summary>
    private static bool IsNextBold(Queue<AsanaHtmlLine> unread, string line)
    {
        if (line.Length == 0 || unread.All(candidate => candidate.Text != line))
            return false;

        AsanaHtmlLine read;
        do
            read = unread.Dequeue();
        while (read.Text != line);

        return read.IsBold;
    }

    private static bool IsAsanaHeading(string line) => HEADINGS.Contains(KeyOf(line));

    private static string KeyOf(string line) => line.Trim().TrimEnd(':').TrimEnd().Replace('’', '\'').ToLowerInvariant();

    [GeneratedRegex(@"^\s*-{10,}\s*$")]
    private static partial Regex Separator();
}
