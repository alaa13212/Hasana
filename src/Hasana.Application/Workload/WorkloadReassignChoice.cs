using Hasana.Application.People;
using Hasana.Application.Refusals;

namespace Hasana.Application.Workload;

/// <summary>
///     Reassigning a task to <paramref name="Person" /> in a team of the Workload, whether or not they have a row there: refused with
///     <paramref name="Refusal" />, or allowed, making them its Suggested assignee in that team's Intake when <paramref name="IsSuggested" /> and its
///     assignee otherwise.
/// </summary>
public sealed record WorkloadReassignChoice(WorkloadSeat Seat, PersonSummary Person, bool IsSuggested, Refusal? Refusal = null)
{
    /// <summary>Whether the mover may pick the member from the Reassign list: only someone they assign directly. A Hand-off to an Intake is made by dragging.</summary>
    public bool IsPickable => Refusal is null && !IsSuggested;
}
