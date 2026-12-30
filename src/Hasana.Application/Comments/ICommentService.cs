using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Comments;

[RemoteService]
public interface ICommentService
{
    /// <summary>
    ///     A task's comments, oldest first, with the deleted ones the caller may restore; refuses with <see cref="Refusal.UnknownTask" /> unless the
    ///     caller may read the task.
    /// </summary>
    Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a comment as the caller, who may read the task, and answers its id; its mentions are the Hasana links in its text. Refuses with
    ///     <see cref="Refusal.TooManyCommentAttachments" />, or <see cref="Refusal.MissingComment" /> for one that shows a reader nothing.
    /// </summary>
    Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the words of a comment the caller wrote, telling only the people it did not mention before; refuses with
    ///     <see cref="Refusal.UnknownComment" />, also for a deleted one, <see cref="Refusal.CommentChangeNotAllowed" />, or <see cref="Refusal.MissingComment" /> when it would show a reader nothing.
    /// </summary>
    Task EditCommentAsync(EditCommentForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a comment the caller wrote, or one that a Rule of a team whose projects they work on added; refuses with <see cref="Refusal.UnknownComment" /> or <see cref="Refusal.CommentChangeNotAllowed" />.</summary>
    Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken);

    /// <summary>Brings back a deleted comment, under the same rule as <see cref="DeleteCommentAsync" />.</summary>
    Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken);
}
