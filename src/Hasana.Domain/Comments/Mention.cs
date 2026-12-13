using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>An item a comment names, by kind and id, recorded when the comment is saved.</summary>
[Index(nameof(Kind), nameof(TargetId))]
public sealed class Mention : IWorkRecord
{
    public long Id { get; set; }

    public long CommentId { get; set; }

    public MentionKind Kind { get; set; }

    /// <summary>The id of the person, task, team, project or portfolio named.</summary>
    public long TargetId { get; set; }

    public Comment Comment { get; set; } = null!;
}
