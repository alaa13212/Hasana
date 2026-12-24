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
}
