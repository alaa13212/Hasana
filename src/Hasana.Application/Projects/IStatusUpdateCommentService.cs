using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

/// <summary>The comments on Status updates: whoever may read the project reads and adds them, and their authors delete and restore them.</summary>
[RemoteService]
public interface IStatusUpdateCommentService
{
    /// <summary>
    ///     The comments of each of the Status updates with <paramref name="statusUpdateIds" />, oldest first, with those the caller deleted;
    ///     refuses with <see cref="Refusal.UnknownStatusUpdate" /> unless the caller may read every one.
    /// </summary>
    Task<IReadOnlyDictionary<long, IReadOnlyList<CommentView>>> GetCommentsAsync(long[] statusUpdateIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a comment as the caller and answers its id, telling the update's author and those it mentions; refuses with
    ///     <see cref="Refusal.UnknownStatusUpdate" />, <see cref="Refusal.MissingComment" />, also for one that shows a reader nothing, and <see cref="Refusal.CommentTooLong" />.
    /// </summary>
    Task<long> AddCommentAsync(NewStatusUpdateCommentForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the words of the caller's own comment, telling only the people it did not mention before; refuses with
    ///     <see cref="Refusal.UnknownComment" />, also for a deleted one, <see cref="Refusal.CommentChangeNotAllowed" />, or <see cref="Refusal.MissingComment" /> when it would show a reader nothing.
    /// </summary>
    Task EditCommentAsync(EditCommentForm form, CancellationToken cancellationToken);

    /// <summary>Deletes the caller's own comment; refuses with <see cref="Refusal.UnknownComment" /> or <see cref="Refusal.CommentChangeNotAllowed" />.</summary>
    Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken);

    /// <summary>Brings back the caller's own deleted comment, under the same rule as <see cref="DeleteCommentAsync" />.</summary>
    Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken);
}
