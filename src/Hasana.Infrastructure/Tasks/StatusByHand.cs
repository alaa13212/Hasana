using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A status to give <paramref name="Task" /> by hand, whose reviews stand as <paramref name="Reviews" /> says.</summary>
internal readonly record struct StatusByHand(TaskItem Task, TaskReviewState Reviews, WorkStatus Status)
{
    /// <summary>Why the task is declined in triage; null for any other change.</summary>
    public string? DeclineReason { get; init; }

    /// <summary>Whether the notices wait until the person closes the offer to undo the change.</summary>
    public bool IsNoticeHeld { get; init; }

    /// <summary>Whether the change is one of a kind that offers Undo: completing an open task, taking a Done one back to To do or declining one, unless it makes the task's next copy.</summary>
    public bool CanUndo
    {
        get
        {
            if (Status == WorkStatus.ToDo)
                return Task.Status == WorkStatus.Done;

            return !Task.IsClosed && !Task.HasNextCopy && (Status == WorkStatus.Done || DeclineReason is not null);
        }
    }
}
