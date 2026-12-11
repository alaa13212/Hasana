using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Comments;

/// <summary>What adding a comment asks: the task and the comment as Markdown.</summary>
public sealed class NewCommentForm
{
    public long TaskId { get; set; }

    [NotBlank(Refusal.MissingComment)]
    [MaxTextLength(Refusal.CommentTooLong, Comment.MAX_BODY_LENGTH)]
    public string Body { get; set; } = string.Empty;
}
