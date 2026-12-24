namespace Hasana.Domain.Search;

/// <summary>Reads Markdown as the rest of Hasana does.</summary>
public interface IMarkdownText
{
    /// <summary>The text of <paramref name="markdown" /> without its mentions and inline attachments.</summary>
    string TextOf(string? markdown);

    /// <summary><paramref name="markdown" /> as it is stored: with the brackets of every Mention empty and without its title, and with checklists as plain lists.</summary>
    string ToStoredMarkdown(string markdown);
}
