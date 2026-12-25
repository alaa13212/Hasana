using System.Text.RegularExpressions;

namespace Hasana.Server.Client.Extensions;

/// <summary>Reads task names from a pasted list.</summary>
public static partial class TaskLineExtensions
{
    /// <summary>The characters that show nothing, such as those that set the direction, as a regular expression lists them.</summary>
    private const string MARKS = @"\u200B\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF";

    private static readonly string[] LINE_ENDINGS = ["\r\n", "\n", "\r"];

    /// <summary>The name each line of <paramref name="text" /> gives a task, in order, without the bullets, numbers and tick boxes it starts with; lines that say nothing else are left out.</summary>
    public static List<string> ToTaskNames(this string text) =>
        text.Split(LINE_ENDINGS, StringSplitOptions.None)
            .Select(line => LineStart().Replace(line, string.Empty).Trim())
            .Where(name => name.Length > 0)
            .ToList();

    [GeneratedRegex($$"""
        ^[\s{{MARKS}}]*
        (?:
            (?:
                (?: [-*+\u2013\u2014] | \(?\d{1,3}(?:\.\d{1,3})*[.\-\u0640] | \[[\sxX\u2713\u2714]?\] ) (?=[{{MARKS}}]*(?:\s|$))
                | \d{1,3}(?:\.\d{1,3})*[.\-\u0640] (?=[{{MARKS}}]*\p{IsArabic}(?<=\p{L}))
                | \(?\d{1,3}(?:\.\d{1,3})*\)
                | o(?=\t)
                | [\u2022\u2023\u2043\u2219\u25A0\u25AA\u25AB\u25BA\u25C6\u25CB\u25CF\u25E6\u27A2\u00B7\uF076\uF0A7\uF0B7\uF0D8\uF0FC] \uFE0F?
                | [\u2610-\u2612\u25A1\u2B1C\u2705\u2713\u2714] \uFE0F?
            )
            [\s{{MARKS}}]*
        )*
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex LineStart();
}
