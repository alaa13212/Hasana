namespace Hasana.Infrastructure.RichText;

/// <summary>A stored text as a page shows it: the Markdown to edit, empty for a reader who may not, and the HTML to read.</summary>
internal sealed record ShownText(string Markdown, string Html);
