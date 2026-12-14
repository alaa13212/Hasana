using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>What a change to a task's reviews did to its status, activity history and open Decision requests.</summary>
public sealed record ReviewTransition(
    WorkStatus PreviousStatus,
    WorkStatus Status,
    IReadOnlyList<ActivityChange> Activity,
    IReadOnlyList<DecisionRequest> WithdrawnDecisions);
