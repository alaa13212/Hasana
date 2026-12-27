using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Comments;

/// <summary>What changing the words of a comment asks: the comment and its new words as Markdown.</summary>
public sealed class EditCommentForm
{
    public long CommentId { get; set; }

    [NotBlank(Refusal.MissingComment)]
    [MaxTextLength(Refusal.CommentTooLong, Comment.MAX_TYPED_BODY_LENGTH)]
    public string Body { get; set; } = string.Empty;
}
