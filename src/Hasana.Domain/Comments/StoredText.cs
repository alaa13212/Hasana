using Hasana.Domain.Search;

namespace Hasana.Domain.Comments;

/// <summary>Rich text as it is stored, with no name or title in a Mention and no checklist.</summary>
public sealed record StoredText
{
    public string Value { get; }

    /// <summary>The words a reader sees in the text, without its Mentions; null while nobody has read them.</summary>
    public string? Words { get; private init; }

    private StoredText(string value) => Value = value;

    /// <summary>What is stored of <paramref name="typed" />.</summary>
    public static StoredText Of(string typed, IMarkdownText markdown, CancellationToken cancellationToken = default) => new(markdown.ToStoredMarkdown(typed, cancellationToken));

    /// <summary><paramref name="stored" />, which is as it is stored already, and the <paramref name="words" /> read in it.</summary>
    public static StoredText OfRead(string stored, string words) => new(stored) { Words = words };

    /// <summary>The text with its attachments replaced or left out as <see cref="IMarkdownText.ReplaceAttachments" /> says.</summary>
    public StoredText WithAttachments(IReadOnlyDictionary<long, long?> replacements, IMarkdownText markdown, CancellationToken cancellationToken = default) =>
        new(markdown.ReplaceAttachments(Value, replacements, cancellationToken));

    /// <summary>The text without white space around it.</summary>
    public StoredText Trim() => new(Value.Trim());
}
