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

    [NotEmpty(Refusal.NoRequiredDeliverable)]
    public List<DeliverableForm> Deliverables { get; set; } = new();

    /// <summary>The Author's words to the reviewers, such as what to look at; empty for none, and not read when the request is changed.</summary>
    [MaxTextLength(Refusal.VerdictCommentTooLong, ReviewRound.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;

    [JsonIgnore]
    public IEnumerable<object> Parts => Deliverables;
}
