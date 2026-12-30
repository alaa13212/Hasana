using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Writes the caller's comments.</summary>
internal interface ICommentWriter
{
    /// <summary>What <paramref name="form" /> adds, once the caller is found to read its task.</summary>
    Task<WrittenComment> ReadAsync(NewCommentForm form, CancellationToken cancellationToken);

    /// <summary>Adds a comment by the caller, with its mentions, attachments, notices and related tasks, to the open change holding <see cref="WrittenComment.TasksToHold" />; refuses with <see cref="Refusal.MissingComment" /> one that shows nothing.</summary>
    Task<Comment> AddAsync(WrittenComment comment, CancellationToken cancellationToken);

    /// <summary>What <paramref name="form" /> changes a comment to.</summary>
    CommentWords Read(EditCommentForm form, CancellationToken cancellationToken);

    /// <summary>Changes the words of <paramref name="comment" />, whose mentions are loaded, following and telling only whom it newly mentions, in the open change holding its task and the tasks it mentions; refuses with <see cref="Refusal.MissingComment" /> when it would show nothing.</summary>
    Task EditAsync(Comment comment, CommentWords edited, CancellationToken cancellationToken);
}
