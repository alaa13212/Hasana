using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Reviews;

/// <summary>What "Request approval" asks, and changing the request later: the task and its deliverables.</summary>
public sealed class RequestApprovalForm : ICompositeForm
{
    /// <summary>How many new pull requests one request links.</summary>
    public const int MAX_NEW_PULL_REQUESTS = 10;

    public long TaskId { get; set; }

    [NotEmpty(Refusal.NoRequiredDeliverable)]
    public List<DeliverableForm> Deliverables { get; set; } = new();

    [JsonIgnore]
    public IEnumerable<object> Parts => Deliverables;
}
