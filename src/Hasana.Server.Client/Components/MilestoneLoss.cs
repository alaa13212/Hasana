using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>The dates a task shows that marking it a Milestone takes away.</summary>
/// <param name="Start">Its Start date; null for none.</param> <param name="OriginalDue">Its Original due date; null for none, or for one that is still its Due date.</param>
public readonly record struct MilestoneLoss(DateOnly? Start, DateOnly? OriginalDue)
{
    /// <summary>Whether any date goes.</summary>
    public bool IsAny => Start is not null || OriginalDue is not null;

    /// <summary>What changing the mark of <paramref name="task" /> takes away; nothing for one that is a Milestone already.</summary>
    public static MilestoneLoss From(TaskDetail task) => task.IsMilestone ? default : new MilestoneLoss(task.StartDate, task.OriginalDueDate == task.DueDate ? null : task.OriginalDueDate);
}
