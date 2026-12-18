namespace Hasana.Domain.Search;

/// <summary>Reads Markdown as the rest of Hasana does.</summary>
public interface IMarkdownText
{
    /// <summary>The text of <paramref name="markdown" /> without its mentions and inline attachments.</summary>
    string TextOf(string? markdown);

    /// <summary><paramref name="markdown" /> with the brackets of every Mention empty and without its title.</summary>
    string WithoutMentionNames(string markdown);
}
