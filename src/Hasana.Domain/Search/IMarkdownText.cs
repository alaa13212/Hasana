namespace Hasana.Domain.Search;

/// <summary>Reads the text a person sees in Markdown.</summary>
public interface IMarkdownText
{
    /// <summary>The text of <paramref name="markdown" /> without its mentions and inline attachments, which search never finds.</summary>
    string TextOf(string? markdown);
}
