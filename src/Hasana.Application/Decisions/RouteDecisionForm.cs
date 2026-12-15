using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Decisions;

/// <summary>What routing an unrouted team Decision request asks: the task, the request and the teammate chosen.</summary>
public sealed class RouteDecisionForm
{
    public long TaskId { get; set; }

    public long DecisionRequestId { get; set; }

    [Chosen(Refusal.MissingDecider)]
    public long? TargetId { get; set; }
}
