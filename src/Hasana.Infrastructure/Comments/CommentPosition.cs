using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>The place of a comment among those of its task: when it was posted, then its id.</summary>
internal readonly record struct CommentPosition(DateTimeOffset PostedAt, long Id)
{
    public static CommentPosition Of(Comment comment) => new(comment.CreatedAt, comment.Id);
}
