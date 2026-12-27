using Hasana.Application.Comments;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Writes the caller's comments.</summary>
internal interface ICommentWriter
{
    /// <summary>What <paramref name="form" /> adds, once the caller is found to read its task.</summary>
    Task<WrittenComment> ReadAsync(NewCommentForm form, CancellationToken cancellationToken);

    /// <summary>Adds a comment by the caller, with its mentions, attachments, notices and related tasks, to the open change holding <see cref="WrittenComment.TasksToHold" />.</summary>
    Task<Comment> AddAsync(WrittenComment comment, CancellationToken cancellationToken);

    /// <summary>What <paramref name="form" /> changes a comment to.</summary>
    EditedComment Read(EditCommentForm form, CancellationToken cancellationToken);

    /// <summary>Changes the words of <paramref name="comment" />, whose mentions are loaded, following and telling only whom it newly mentions, in the open change holding its task and the tasks it mentions.</summary>
    Task EditAsync(Comment comment, EditedComment edited, CancellationToken cancellationToken);
}
