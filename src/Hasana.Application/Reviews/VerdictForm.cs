using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What answering a review asks: the task, the deliverable and its round answered, the verdict and a comment.</summary>
public sealed class VerdictForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The number of the round on the reviewer's screen, so that a verdict never lands on a later one.</summary>
    public int Round { get; set; }

    /// <summary>How often the work of the round had changed on the reviewer's screen.</summary>
    public int Revision { get; set; }

    [DefinedValue(Refusal.UnknownVerdict)]
    public Verdict Verdict { get; set; }

    /// <summary>The reviewer's words as Markdown.</summary>
    [NotBlank(Refusal.MissingVerdictComment, Unless = nameof(IsApproval))]
    [MaxTextLength(Refusal.VerdictCommentTooLong, ReviewVerdict.MAX_TYPED_COMMENT_LENGTH)]
    public string Comment { get; set; } = string.Empty;

    /// <summary>Whether it takes the place of the verdict the reviewer gave before on the round; a Comment then takes that back.</summary>
    public bool IsChange { get; set; }

    /// <summary>Whether the verdict is Approve, the one that needs no comment.</summary>
    public bool IsApproval => Verdict == Verdict.Approve;
}
