using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

/// <summary>Moves a task's Start date and Due date, and undoes a move.</summary>
[RemoteService]
public interface ITaskDateService
{
    /// <summary>Moves an open task's dates, for the assignee or a lead or Dispatcher, and answers what moved with the token that undoes it.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.ClosedTaskDatesNotChanged" />, <see cref="Refusal.DueDateNotAllowed" />, <see cref="Refusal.StartDateNotInIntake" />,
    ///     <see cref="Refusal.StartDateNeedsDueDate" />, <see cref="Refusal.StartDateAfterDueDate" />, <see cref="Refusal.UnknownDueDateReasonPreset" /> or <see cref="Refusal.DueDateReasonTooLong" />.
    /// </remarks>
    Task<DateChangeResult> ChangeDatesAsync(ChangeDatesForm form, CancellationToken cancellationToken);

    /// <summary>Undoes the caller's own move as if it never happened; those already told of it are told the dates are back.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.DateUndoExpired" />, after five minutes or for anyone else, <see cref="Refusal.UndoDatesChangedSince" />
    ///     when a date it moved changed since, or as <see cref="ChangeDatesAsync" /> does.
    /// </remarks>
    Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>Sends the notices the caller's move still holds; does nothing when it holds none.</summary>
    Task CloseDateChangeAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>Gives the reason for the caller's own move of a Due date.</summary>
    /// <remarks>Refuses with <see cref="Refusal.DateUndoExpired" />, <see cref="Refusal.UnknownDueDateReasonPreset" /> or <see cref="Refusal.DueDateReasonTooLong" />.</remarks>
    Task GiveDateChangeReasonAsync(DateChangeReasonForm form, CancellationToken cancellationToken);
}
