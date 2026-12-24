using Hasana.Application.Extensions;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Search;

/// <summary>Reads the text of Markdown with the parse the rest of Hasana uses.</summary>
internal sealed class MarkdownText : IMarkdownText
{
    /// <summary>Ends <see cref="TextOf" />.</summary>
    public CancellationToken Stop { get; init; }

    public string TextOf(string? markdown) => string.IsNullOrEmpty(markdown) ? string.Empty : markdown.ParseMarkdown(Stop).PlainText();

    public string ToStoredMarkdown(string markdown, CancellationToken cancellationToken) => markdown.ToStoredMarkdown(cancellationToken);

    public string ReplaceAttachments(string markdown, IReadOnlyDictionary<long, long?> replacements, CancellationToken cancellationToken) =>
        markdown.ReplaceAttachments(replacements, cancellationToken);
}
