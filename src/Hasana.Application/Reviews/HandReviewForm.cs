using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Reviews;

/// <summary>What handing a deliverable review to a teammate asks: the task, the deliverable and the teammate.</summary>
public sealed class HandReviewForm
{
    public long TaskId { get; set; }

    public long DeliverableId { get; set; }

    [Chosen(Refusal.MissingReviewer)]
    public long? TargetId { get; set; }
}
