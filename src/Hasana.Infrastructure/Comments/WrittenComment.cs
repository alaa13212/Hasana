using Hasana.Application.Comments;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Comments;

/// <summary>A comment about to be added: its form and its words.</summary>
internal sealed record WrittenComment(NewCommentForm Form, CommentWords Words)
{
    /// <summary>The ids of the tasks a change holds to add the comment: its task and the tasks it mentions.</summary>
    public long[] TasksToHold => [Form.TaskId, .. Words.Mentions.IdsOf(MentionKind.Task)];
}
