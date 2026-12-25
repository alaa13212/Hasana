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

    /// <summary>What reassigning a task to <paramref name="person" /> does.</summary>
    public static WorkloadReassignChoice From(PersonSummary person, WorkloadReassignReadout readout) => new(readout.Seat, person, readout.IsSuggested, readout.Refusal);
}

/// <summary>The seat of a person in a team, whether reassigning a task to it only suggests them, and why it is refused; null when it is not.</summary>
public readonly record struct WorkloadReassignReadout(WorkloadSeat Seat, bool IsSuggested, Refusal? Refusal);
