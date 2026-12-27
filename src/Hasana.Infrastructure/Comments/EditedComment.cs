using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>The new words of a comment as they are stored and what those mention.</summary>
internal sealed record EditedComment(StoredText Body, IReadOnlyList<MentionLink> Mentions);
