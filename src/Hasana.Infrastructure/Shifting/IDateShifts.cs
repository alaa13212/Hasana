using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Moves the dependents of tasks whose dates move, as each one's owning project's Shift mode says.</summary>
internal interface IDateShifts
{
    /// <summary>A new ticket for a Date change the caller makes now.</summary>
    DateChangeTicket IssueTicket(bool isNoticeHeld);

    /// <summary>
    ///     Runs <paramref name="decide" /> in one change holding the tasks with <paramref name="rootIds" /> and every task that waits on them, directly or
    ///     through others; run again when another task starts waiting on them meanwhile.
    /// </summary>
    Task ChangeWithDependentsAsync(long[] rootIds, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>
    ///     Shifts the dependents <paramref name="cause" /> moves, within <see cref="ChangeWithDependentsAsync" /> of its tasks, as pushes of the caller, each
    ///     undone under the cause's token; answers what moved and what was kept with why.
    /// </summary>
    Task<ShiftList> ShiftAsync(ShiftCause cause, CancellationToken cancellationToken);

    /// <summary>
    ///     Shifts the blocked tasks of <paramref name="links" />, just added or retyped, that now overlap, and their dependents, as <see cref="ShiftAsync" />
    ///     does; answers them with the token that undoes them when any moved.
    /// </summary>
    Task<DateChangeResult> ShiftLinksAsync(IReadOnlyList<Dependency> links, bool isNoticeHeld, CancellationToken cancellationToken);
}
