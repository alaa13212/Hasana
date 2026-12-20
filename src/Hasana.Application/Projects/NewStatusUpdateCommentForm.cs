using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Projects;

/// <summary>What commenting on a Status update asks: the update and the comment as Markdown.</summary>
public sealed class NewStatusUpdateCommentForm
{
    public long StatusUpdateId { get; set; }

    [NotBlank(Refusal.MissingComment)]
    [MaxTextLength(Refusal.CommentTooLong, Comment.MAX_TYPED_BODY_LENGTH)]
    public string Body { get; set; } = string.Empty;
}
