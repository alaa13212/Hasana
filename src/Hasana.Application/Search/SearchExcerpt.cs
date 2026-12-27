using Hasana.Domain.Search;

namespace Hasana.Application.Search;

/// <summary>The part of a task's text that has a word of a search, with that word in <paramref name="Match" />.</summary>
public sealed record SearchExcerpt(SearchPlace Place, string Before, string Match, string After)
{
    /// <summary>How many characters before the word an excerpt has at most.</summary>
    public const int MAX_BEFORE = 40;

    /// <summary>How many characters after the word an excerpt has at most.</summary>
    public const int MAX_AFTER = 120;

    private const char CUT = '…';

    /// <summary>The part of the text of <paramref name="readout" /> around the first of <paramref name="terms" /> it has; null when it has none.</summary>
    public static SearchExcerpt? From(SearchExcerptReadout readout, IReadOnlyList<SearchTerm> terms)
    {
        string text = readout.Text;
        foreach (SearchTerm term in terms)
        {
            if (SearchFolding.Find(text, term) is not { } found)
                continue;

            (int start, int length) = found.GetOffsetAndLength(text.Length);
            return new SearchExcerpt(readout.Place, StartOf(text[..start]), EndOf(text.Substring(start, length)), EndOf(text[(start + length)..]));
        }

        return null;
    }

    private static string StartOf(string before)
    {
        string line = OnOneLine(before).TrimStart();
        if (line.Length <= MAX_BEFORE)
            return line;

        string end = line[^MAX_BEFORE..];
        return CUT + end[(end.IndexOf(' ') + 1)..];
    }

    private static string EndOf(string after)
    {
        string line = OnOneLine(after).TrimEnd();
        if (line.Length <= MAX_AFTER)
            return line;

        string start = line[..MAX_AFTER];
        int lastSpace = start.LastIndexOf(' ');
        return (lastSpace < 0 ? start : start[..lastSpace]) + CUT;
    }

    private static string OnOneLine(string text) => text.ReplaceLineEndings(" ");
}

/// <summary>A text of a task that a search reads, without its Markdown, and which one it is.</summary>
public readonly record struct SearchExcerptReadout(SearchPlace Place, string Text);
