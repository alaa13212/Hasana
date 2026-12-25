using Hasana.Domain;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item a person may mention or open by its name.</summary>
internal sealed record MentionCandidate : INamed
{
    public required MentionKind Kind { get; init; }

    public required long Id { get; init; }

    public required string Name { get; init; }

    /// <summary>The folded text a search matches the item by, which starts with its name.</summary>
    public required string SearchText { get; init; }

    /// <summary>Whether the item is a closed task or an archived project.</summary>
    public required bool IsClosed { get; init; }

    /// <summary>Whether the item stands before others that match as well: a task of the project written in, or a project the person pinned.</summary>
    public required bool IsPreferred { get; init; }

    /// <summary>What a Mention of the item points at.</summary>
    public MentionLink Link => new(Kind, Id);
}
