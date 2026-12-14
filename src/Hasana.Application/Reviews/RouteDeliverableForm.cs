using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Reviews;

/// <summary>What routing an unrouted team deliverable asks: the task, the deliverable and the teammate chosen.</summary>
public sealed class RouteDeliverableForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    [Chosen(Refusal.MissingReviewer)]
    public long? TargetId { get; set; }
}
