using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Search;

/// <summary>Reads Markdown the way the rest of Hasana does, so that search finds exactly what a reader sees.</summary>
internal sealed class MarkdownText : IMarkdownText
{
    public string TextOf(string? markdown) => string.IsNullOrEmpty(markdown) ? string.Empty : markdown.ParseMarkdown().PlainText();
}
