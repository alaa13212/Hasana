using Hasana.Domain.Search;

namespace Hasana.Domain.Comments;

/// <summary>Rich text as it is stored, with no name or title in a Mention and no checklist.</summary>
public sealed record StoredText
{
    public string Value { get; }

    private StoredText(string value) => Value = value;

    /// <summary>What is stored of <paramref name="typed" />.</summary>
    public static StoredText Of(string typed, IMarkdownText markdown) => new(markdown.ToStoredMarkdown(typed));

    /// <summary>The text with each attachment it shows or links, by its id among <paramref name="replacements" />, replaced by the one with the id it has there.</summary>
    public StoredText WithAttachments(IReadOnlyDictionary<long, long> replacements) => new(MentionLink.ReplaceAttachments(Value, replacements));

    /// <summary>The text without white space around it.</summary>
    public StoredText Trim() => new(Value.Trim());
}
