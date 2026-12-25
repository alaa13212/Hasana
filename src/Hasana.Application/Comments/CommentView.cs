using Hasana.Application.Attachments;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Domain.Comments;

namespace Hasana.Application.Comments;

/// <summary>A comment as a task's pane or a Status update shows it, with its HTML and, on a task unless it is deleted, attachments.</summary>
/// <param name="IsDeleted">Whether it is deleted; only those who may restore it see a deleted comment.</param>
/// <param name="IsOwn">Whether the caller may delete it and restore it: they wrote it, or work on the projects of the team whose Rule did.</param>
public sealed record CommentView(long Id, ActorSummary Author, string BodyHtml, DateTimeOffset CreatedAt, bool IsDeleted, bool IsOwn, IReadOnlyList<AttachmentView>? Attachments = null)
{
    /// <summary>The Likes of the comment; null for a comment that takes none: a deleted one, and one on a Status update.</summary>
    public LikesView? Likes { get; init; }

    /// <summary>The view of <paramref name="comment" /> as <paramref name="reading" /> shows it, without attachments.</summary>
    public static CommentView From(IWrittenComment comment, CommentReading reading) =>
        new(comment.Id, ActorSummary.OfAuthor(comment), reading.BodyHtml, comment.CreatedAt, comment.IsDeleted, comment.AuthorId == reading.CallerId);

    /// <summary>
    ///     The view of <paramref name="comment" /> on a task as <paramref name="reading" /> shows it, by its Rule when one added it, with its Likes and its attachments, which its author
    ///     may remove, unless it is deleted; each attachment needs whoever added it loaded.
    /// </summary>
    public static CommentView OnTask(Comment comment, CommentReading reading) =>
        From(comment, reading) with
        {
            Author = ActorSummary.OfCommenter(comment, reading.IsRuleKnown),
            IsOwn = comment.AuthorId == reading.CallerId || reading.IsOfTheirRule,
            Attachments = comment.IsDeleted ? [] : AttachmentView.ListOf(comment.Attachments, _ => comment.AuthorId == reading.CallerId),
            Likes = comment.IsDeleted ? null : reading.Likes,
        };
}
