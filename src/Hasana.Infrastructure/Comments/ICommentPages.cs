using Hasana.Application.Comments;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Comments;

/// <summary>Reads the comments of a task a page at a time.</summary>
internal interface ICommentPages
{
    /// <summary>The comments of <paramref name="slice" />, counted from the newest, that <see cref="ICommentService.GetCommentsAsync" /> shows; refuses with <see cref="Refusal.UnknownTask" /> as it does.</summary>
    Task<CommentPage> ReadNewestAsync(long taskId, CommentSlice slice, CancellationToken cancellationToken);
}
