using Hasana.Application.Comments;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Comments;

/// <summary>A comment about to be added: its form, its body as it is stored and what that mentions.</summary>
internal sealed record WrittenComment(NewCommentForm Form, StoredText Body, IReadOnlyList<MentionLink> Mentions)
{
    /// <summary>The ids of the tasks a change holds to add the comment: its task and the tasks it mentions.</summary>
    public long[] TasksToHold => [Form.TaskId, .. Mentions.IdsOf(MentionKind.Task)];
}
