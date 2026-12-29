using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What "Request approval" asks, and changing the request later: the task and its deliverables.</summary>
public sealed class RequestApprovalForm : ICompositeForm
{
    /// <summary>How many new pull requests one request links.</summary>
    public const int MAX_NEW_PULL_REQUESTS = 10;

    public long TaskId { get; set; }

    public List<DeliverableForm> Deliverables { get; set; } = new();

    /// <summary>Whether a deliverable holds the review up; one asked with a Review type may join others that do.</summary>
    [JsonIgnore]
    [Complete(Refusal.NoRequiredDeliverable)]
    public bool HasRequiredDeliverable => Deliverables.Any(deliverable => !deliverable.IsOptional || deliverable.TypeId is not null);

    /// <summary>The Author's words to the reviewers, such as what to look at; empty for none, and not read when the request is changed.</summary>
    [MaxTextLength(Refusal.VerdictCommentTooLong, ReviewRound.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    [JsonIgnore]
    public IEnumerable<object> Parts => Deliverables;
}
