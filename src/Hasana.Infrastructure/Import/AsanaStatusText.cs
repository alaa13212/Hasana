using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.Import;

/// <summary>What an Asana status update says, as the two text parts of a Hasana one in Markdown, uncut.</summary>
internal sealed partial record AsanaStatusText(string CurrentProgress, string NextSteps)
{
    private const string NEXT_STEPS = "next steps";

    /// <summary>The headings Asana's editor gives the sections of a status update, in lower case.</summary>
    private static readonly HashSet<string> HEADINGS = ["summary", "what we've accomplished", "what's blocked", NEXT_STEPS];

    /// <summary>
    ///     The parts of <paramref name="text" />, in which each section follows a line with its heading alone: what stands under Next steps is what is next, and all else is the current progress, each other
    ///     section with its heading in bold. A heading with nothing under it and the lines of dashes between sections are left out.
    /// </summary>
    public static AsanaStatusText Of(string? text)
    {
        List<string> current = new();
        List<string> next = new();
        string? heading = null;
        List<string> lines = new();
        foreach (string line in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
        {
            if (Separator().IsMatch(line))
                continue;

            if (!HEADINGS.Contains(KeyOf(line)))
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
            string body = AsanaText.ToMarkdown(string.Join('\n', lines), int.MaxValue);
            lines.Clear();
            if (body.Length == 0)
                return;

            if (heading is not null && KeyOf(heading) == NEXT_STEPS)
                next.Add(body);
            else
                current.Add(heading is null ? body : $"**{heading}**\n\n{body}");
        }
    }

    private static string KeyOf(string line) => line.Trim().Replace('’', '\'').ToLowerInvariant();

    [GeneratedRegex(@"^\s*-{10,}\s*$")]
    private static partial Regex Separator();
}
