using Hasana.Application.Comments;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Writes the caller's comments.</summary>
internal interface ICommentWriter
{
    /// <summary>Adds a comment by the caller, with its mentions, attachments, notices and related tasks, to the open change holding the task and the tasks the comment mentions.</summary>
    Task<Comment> AddAsync(NewCommentForm form, CancellationToken cancellationToken);
}
