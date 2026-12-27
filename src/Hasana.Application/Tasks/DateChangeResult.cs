using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task's dates before and after a Date change, the dependents it shifted and kept, and the token that undoes it all.</summary>
public sealed record DateChangeResult
{
    /// <summary>The result of a change that moved nothing.</summary>
    public static readonly DateChangeResult NONE = new();

    /// <summary>What undoes the change until <see cref="UndoExpiresAt" />; null when nothing changed or the change offers no Undo.</summary>
    public Guid? UndoToken { get; init; }

    /// <summary>When <see cref="UndoToken" /> stops working; null when nothing changed or the change offers no Undo.</summary>
    public DateTimeOffset? UndoExpiresAt { get; init; }

    public DateMove Due { get; init; }

    public DateMove Start { get; init; }

    /// <summary>Whether the task is a Milestone, whose plain date asks no reason.</summary>
    public bool IsMilestone { get; init; }

    /// <summary>Whether the Due date moved later on a task that is no Milestone, which a reason may explain.</summary>
    public bool IsPushedLater => !IsMilestone && Due.To > Due.From;

    /// <summary>Whether clearing the Due date stopped the task's Repeat.</summary>
    public bool DidStopRepeat { get; init; }

    /// <summary>The dependent tasks the change shifted, in the order they moved.</summary>
    public IReadOnlyList<ShiftedTask> Shifted { get; init; } = [];

    /// <summary>The dependent tasks left in conflict, with why.</summary>
    public IReadOnlyList<KeptTask> Kept { get; init; } = [];

    /// <summary>What a change of <paramref name="task" />'s own dates did to it, before any shift.</summary>
    public static DateChangeResult From(TaskItem task, DateChangeReadout readout) => new()
    {
        Due = new DateMove(readout.DueBefore, task.DueDate),
        Start = new DateMove(readout.StartBefore, task.StartDate),
        DidStopRepeat = readout.DidStopRepeat,
        IsMilestone = task.IsMilestone,
    };

    /// <summary>What moving a task's own dates, is expected to give, before the server says what it shifts and what undoes it.</summary>
    public static DateChangeResult Expected(DateMove start, DateMove due) => new() { Start = start, Due = due };

    /// <summary>This change as that of a Milestone, or of a plain task.</summary>
    public DateChangeResult Marked(bool isMilestone) => this with { IsMilestone = isMilestone };

    /// <summary>The result of a change that moved dependents alone.</summary>
    public static DateChangeResult OfShifts(DateShiftReadout shifts) => NONE.WithShifts(shifts);

    /// <summary>This change with the dependents it shifted and kept, and what undoes it all.</summary>
    public DateChangeResult WithShifts(DateShiftReadout shifts) =>
        this with { UndoToken = shifts.UndoToken, UndoExpiresAt = shifts.UndoExpiresAt, Shifted = shifts.Shifted, Kept = shifts.Kept };
}

/// <summary>A task's dates before a change, and whether it stopped the task's Repeat.</summary>
public readonly record struct DateChangeReadout(DateOnly? DueBefore, DateOnly? StartBefore, bool DidStopRepeat);
