using Hasana.Application.Comments;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Writes the caller's comments.</summary>
internal interface ICommentWriter
{
    /// <summary>The ids of the tasks a change holds to add <paramref name="form" />: its task and the tasks the comment mentions.</summary>
    long[] TasksToHold(NewCommentForm form);

    /// <summary>Adds a comment by the caller, with its mentions, attachments, notices and related tasks, to the open change holding <see cref="TasksToHold" />.</summary>
    Task<Comment> AddAsync(NewCommentForm form, CancellationToken cancellationToken);
}
