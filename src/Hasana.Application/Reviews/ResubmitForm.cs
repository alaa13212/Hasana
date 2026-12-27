using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What asking for approval again asks: the task and which of its deliverables, with the link it now carries if changed and a note to the reviewers.</summary>
public sealed class ResubmitForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The link the next round carries; null keeps the one the deliverable has.</summary>
    [MaxTextLength(Refusal.InvalidDeliverableLink, DeliverableLink.MAX_LENGTH, When = nameof(HasLink))]
    public string? Link { get; set; }

    /// <summary>The Author's words to the reviewers, such as what changed; empty for none.</summary>
    [MaxTextLength(Refusal.VerdictCommentTooLong, ReviewRound.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>Whether the next round carries a link of its own.</summary>
    public bool HasLink => Link is not null;
}
