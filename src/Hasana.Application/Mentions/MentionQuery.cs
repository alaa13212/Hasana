using Hasana.Domain.Comments;

namespace Hasana.Application.Mentions;

/// <summary>Which item is asked for.</summary>
public sealed class MentionQuery
{
    public MentionKind Kind { get; set; }

    public long Id { get; set; }
}
