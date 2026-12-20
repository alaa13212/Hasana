using Hasana.Application.Refusals;

namespace Hasana.Application.Workload;

/// <summary>
///     Reassigning a task to a member's row: refused with <paramref name="Refusal" />, or allowed, making the member its Suggested assignee in their team's
///     Intake when <paramref name="IsSuggested" /> and its assignee otherwise.
/// </summary>
public sealed record WorkloadReassignChoice(WorkloadSeat Seat, bool IsSuggested, Refusal? Refusal = null)
{
    /// <summary>Whether the mover may pick the member from the Reassign list: only someone they assign directly. A Hand-off to an Intake is made by dragging.</summary>
    public bool IsPickable => Refusal is null && !IsSuggested;
}
