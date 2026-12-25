using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item a person may mention, or open by its name.</summary>
internal sealed record MentionCandidate : NamedCandidate
{
    public required MentionKind Kind { get; init; }

    /// <summary>What a Mention of the item points at.</summary>
    public MentionLink Link => new(Kind, Id);
}
