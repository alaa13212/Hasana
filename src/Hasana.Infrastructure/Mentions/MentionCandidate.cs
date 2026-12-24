using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item the writer may mention.</summary>
internal sealed record MentionCandidate
{
    public required MentionKind Kind { get; init; }

    public required long Id { get; init; }

    public required string Name { get; init; }

    /// <summary>The folded text a search matches the item by, which starts with its name.</summary>
    public required string SearchText { get; init; }

    /// <summary>Whether the item is a closed task.</summary>
    public required bool IsClosed { get; init; }

    /// <summary>Whether the item is a task of the project written in.</summary>
    public required bool IsHere { get; init; }

    /// <summary>What a Mention of the item points at.</summary>
    public MentionLink Link => new(Kind, Id);
}
