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
    ///     <see cref="Refusal.UnknownStatusUpdate" />, <see cref="Refusal.MissingComment" /> and <see cref="Refusal.CommentTooLong" />.
    /// </summary>
    Task<long> AddCommentAsync(NewStatusUpdateCommentForm form, CancellationToken cancellationToken);

    /// <summary>The HTML a comment written as <paramref name="markdown" /> shows as; refuses as <see cref="AddCommentAsync" /> does for its words.</summary>
    Task<string> PreviewCommentAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>Deletes the caller's own comment; refuses with <see cref="Refusal.UnknownComment" /> or <see cref="Refusal.CommentChangeNotAllowed" />.</summary>
    Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken);

    /// <summary>Brings back the caller's own deleted comment, under the same rule as <see cref="DeleteCommentAsync" />.</summary>
    Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken);
}
