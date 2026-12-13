using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Intake;

/// <summary>What asking the Requester of an Intake item asks: the task and the question as Markdown.</summary>
public sealed class AskRequesterForm
{
    public long TaskId { get; set; }

    [NotBlank(Refusal.MissingQuestion)]
    [MaxTextLength(Refusal.CommentTooLong, Comment.MAX_BODY_LENGTH)]
    public string Question { get; set; } = string.Empty;
}
