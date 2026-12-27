using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Moves the dependents of tasks whose dates move, as each one's owning project's Shift mode says.</summary>
internal interface IDateShifts
{
    /// <summary>A new ticket for a Date change the Actor makes now; null for an Actor that is no person, who can undo nothing.</summary>
    DateChangeTicket? IssueTicket(bool isNoticeHeld);

    /// <summary>
    ///     Runs <paramref name="decide" /> in one change holding the roots, and every task downstream of those that may move later; <paramref name="decide" /> gets the downstream it holds, or null.
    ///     Refuses with <see cref="Refusal.TooManyDependentsToShift" /> past <see cref="HeldDownstream.MAX_TASKS" /> tasks or <see cref="HeldDownstream.MAX_DEPTH" /> steps, which tells that a
    ///     root has dependents, so what a person asks for checks first that they may read the roots.
    /// </summary>
    Task ChangeWithDependentsAsync(ShiftRoots roots, Func<HeldDownstream?, Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     The dependents <paramref name="cause" /> moved, as pushes of the caller undone under its token if it has a ticket, and those it left in conflict with why. Tells the
    ///     assignees of the open dependents a moved task left in conflict, and of the tasks moved by hand or by a Rule now in conflict with a task they wait on, or, when its
    ///     ticket holds notices, holds those notices under its token until its changes are closed or end, and drops them when they are undone.
    /// </summary>
    Task<ShiftList> ShiftAsync(ShiftCause cause, CancellationToken cancellationToken);
}
