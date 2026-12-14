using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What declining to review a deliverable asks: the task, the deliverable and a reason.</summary>
public sealed class DeclineReviewForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    [NotBlank(Refusal.MissingVerdictComment)]
    [MaxTextLength(Refusal.VerdictCommentTooLong, ReviewVerdict.MAX_COMMENT_LENGTH)]
    public string Comment { get; set; } = string.Empty;
}
