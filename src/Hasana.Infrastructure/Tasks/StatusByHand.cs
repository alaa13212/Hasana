using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A status to give <paramref name="Task" /> by hand, whose reviews stand as <paramref name="Reviews" /> says.</summary>
internal readonly record struct StatusByHand(TaskItem Task, TaskReviewState Reviews, WorkStatus Status)
{
    /// <summary>Why the task is declined in triage; null for any other change.</summary>
    public string? DeclineReason { get; init; }

    /// <summary>Whether the task is merged, in triage, into the one it repeats.</summary>
    public bool IsMerge { get; init; }

    /// <summary>Whether the notices wait until the person closes the offer to undo the change.</summary>
    public bool IsNoticeHeld { get; init; }

    /// <summary>Whether the task is changed with the others of a Selection, which offers no Undo.</summary>
    public bool IsInSelection { get; init; }

    /// <summary>Whether the change is one of a kind that offers Undo: starting a task to do, taking one in progress or Done back to To do, completing, declining or merging an open one, unless it makes the task's next copy or is made to a Selection.</summary>
    public bool CanUndo
    {
        get
        {
            if (IsInSelection)
                return false;

            if (Status == WorkStatus.ToDo)
                return Task.Status is WorkStatus.Done or WorkStatus.InProgress;

            if (Status == WorkStatus.InProgress)
                return Task.Status == WorkStatus.ToDo;

            return !Task.IsClosed && !Task.HasNextCopy && (Status == WorkStatus.Done || DeclineReason is not null || IsMerge);
        }
    }
}
