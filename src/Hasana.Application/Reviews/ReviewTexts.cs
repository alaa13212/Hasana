namespace Hasana.Application.Reviews;

/// <summary>The Rich text of a task's Reviews as the reader sees it, found by how it is stored.</summary>
/// <param name="Htmls">The HTML of each text.</param>
/// <param name="Markdowns">Each text as Markdown with its mentions named for editing; none for one the reader may not change.</param>
public sealed record ReviewTexts(IReadOnlyDictionary<string, string> Htmls, IReadOnlyDictionary<string, string> Markdowns)
{
    /// <summary>The HTML of <paramref name="stored" />; empty for an empty text.</summary>
    public string HtmlOf(string stored) => stored.Length == 0 ? string.Empty : Htmls[stored];

    /// <summary><paramref name="stored" /> as the reader edits it; empty when they may not.</summary>
    public string MarkdownOf(string stored) => Markdowns.GetValueOrDefault(stored, string.Empty);
}
