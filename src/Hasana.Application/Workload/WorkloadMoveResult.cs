using Hasana.Application.Tasks;

namespace Hasana.Application.Workload;

/// <summary>What a Workload move changed: its Date change, with the token that undoes it, and whether the member became the Suggested assignee in their team's Intake.</summary>
public sealed record WorkloadMoveResult(DateChangeResult Dates, bool IsSuggested);
