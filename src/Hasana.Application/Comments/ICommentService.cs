using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Comments;

[RemoteService]
public interface ICommentService
{
    /// <summary>
    ///     A task's comments, oldest first, with those the caller deleted; refuses with <see cref="Refusal.UnknownTask" /> unless the
    ///     caller may read the task.
    /// </summary>
    Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Adds a comment as the caller, who may read the task, and answers its id; its mentions are the Hasana links in its text.</summary>
    Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken);

    /// <summary>The HTML a comment written as <paramref name="markdown" /> would show, without saving it; refuses with <see cref="Refusal.MissingComment" /> when it is blank and <see cref="Refusal.CommentTooLong" /> when it is too long.</summary>
    Task<string> PreviewCommentAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>Deletes the caller's own comment; refuses with <see cref="Refusal.UnknownComment" /> or <see cref="Refusal.CommentChangeNotAllowed" />.</summary>
    Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken);

    /// <summary>Brings back the caller's own deleted comment, under the same rule as <see cref="DeleteCommentAsync" />.</summary>
    Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken);
}
