using Hasana.Domain.Search;

namespace Hasana.Domain.Comments;

/// <summary>Rich text as it is stored, with no name or title in a Mention and no checklist.</summary>
public sealed record StoredText
{
    public string Value { get; }

    private StoredText(string value) => Value = value;

    /// <summary>What is stored of <paramref name="typed" />.</summary>
    public static StoredText Of(string typed, IMarkdownText markdown) => new(markdown.ToStoredMarkdown(typed));

    /// <summary>The text without white space around it.</summary>
    public StoredText Trim() => new(Value.Trim());
}
